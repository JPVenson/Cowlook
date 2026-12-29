using System.Buffers.Text;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Notices;

internal sealed class NoticeService(IPushTargetRepository targets, IUnitOfWork unitOfWork, ISettingsService settings, NoticeSender sender, PushKey key, NotificationOptions options) : INoticeService
{
    public async Task<NoticeTargetResponse> GetAsync(SessionDto session, CancellationToken cancellationToken)
    {
        if (!options.IsPushEnabled || session.IsSharedComputer)
        {
            return new(options.IsPushEnabled ? NoticeTargetStates.SharedComputer : NoticeTargetStates.Unavailable);
        }

        var target = await FindAsync(session, cancellationToken);
        return new(target is null ? NoticeTargetStates.Off : NoticeTargetStates.On, key.Public, target?.ShowsDetails ?? true);
    }

    public async Task<NoticeTargetResponse> SetAsync(SessionDto session, NoticeTargetRequest request, CancellationToken cancellationToken)
    {
        if (!options.IsPushEnabled || session.IsSharedComputer)
        {
            return await GetAsync(session, cancellationToken);
        }

        var zone = Groupware.GroupwareInput.ToZone(request.Zone, "zone").Id;
        if (!PushClient.IsKnown(request.Endpoint))
        {
            throw new RequestRefusedException(ProblemCodes.ValidationFailed, "endpoint: this push service is not known.");
        }

        if (Decode(request.Key, PushCipher.KeySize) is not { } browserKey || !PushCipher.IsKey(browserKey))
        {
            throw new RequestRefusedException(ProblemCodes.ValidationFailed, "key: this is no public key.");
        }

        var secret = Decode(request.Secret, PushCipher.SecretSize) ?? throw new RequestRefusedException(ProblemCodes.ValidationFailed, "secret: sixteen bytes are needed.");
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await targets.PutAsync(session.Scope, new(session.Id, session.PrincipalId, request.Endpoint, browserKey, secret, zone, request.Language, request.ShowsDetails), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(NoticeTargetStates.On, key.Public, request.ShowsDetails);
    }

    public Task RemoveAsync(SessionDto session, CancellationToken cancellationToken) => targets.DeleteAsync(session.Scope, session.Id, cancellationToken);

    public async Task<bool> TryAsync(SessionDto session, CancellationToken cancellationToken)
    {
        if (await FindAsync(session, cancellationToken) is not { } target)
        {
            return false;
        }

        var general = (await settings.GetAsync(session.Scope, cancellationToken)).Values.General;
        var text = new NoticeText(target.Language, general.TimeFormat);
        return await sender.SendAsync(session.Scope, [target], _ => new("test", "test", text.TestTitle, text.TestBody, "/mail"), TimeSpan.FromMinutes(1), cancellationToken) == 1;
    }

    private async Task<PushTargetDto?> FindAsync(SessionDto session, CancellationToken cancellationToken) =>
        (await targets.ListAsync(session.Scope, cancellationToken)).FirstOrDefault(target => target.SessionId == session.Id);

    private static byte[]? Decode(string text, int length)
    {
        try
        {
            return Base64Url.DecodeFromChars(text) is { } data && data.Length == length ? data : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
