using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services;

internal sealed class QuarantineService(
    IAccountRepository accounts, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork, IBroker broker, IMessageReader reader, RenderPool renderer, MailServers servers,
    HostingOptions hosting, TimeProvider clock) : IQuarantineService
{
    public async Task<QuarantineList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await FindAsync(scope, accountId, cancellationToken);
        return new([.. (await AskAsync(() => broker.ListQuarantineAsync(grantId, cancellationToken)))
            .Select(item => new QuarantineItem(item.Id, item.Sender, item.Subject, item.HeldAt, item.Score, item.HasVirus ? "virus" : item.IsRejected ? "rejected" : "junk", !item.HasVirus))]);
    }

    public async Task<QuarantinePreview> PreviewAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken)
    {
        var (_, grantId) = await FindAsync(scope, accountId, cancellationToken);
        var content = await AskAsync(() => broker.ReadQuarantinedAsync(grantId, id, cancellationToken)) ?? throw new ResourceNotFoundException("quarantined message");
        if (content.Message is not { } message)
        {
            return new(null, [], content.Facts.Subject, null, null, []);
        }

        using var stream = new MemoryStream(message);
        var letterhead = reader.ReadLetterhead(stream);

        // The filter had its reasons. So there are no pictures and no layout, which make a forgery look genuine, and nothing to click at.
        var rendered = await renderer.RenderAsync(scope.PrincipalId, () => Task.FromResult<Stream>(new MemoryStream(message)), new RenderOptions
        {
            ImageSource = $"{hosting.PublicUrl}{Routes.ApiPrefix}/images/", InlineImageUrl = _ => null, TextOnly = true, WithoutLinks = true
        }, cancellationToken);
        return new(letterhead.From?.ToAddress(), letterhead.To.ToAddresses(), letterhead.Subject, letterhead.Date, rendered.Body.Html,
            [.. rendered.Content.Attachments.Where(attachment => !attachment.IsInline).Select(attachment => attachment.Name)]);
    }

    public async Task ReleaseAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken)
    {
        if (!await ChangeAsync(scope, accountId, id, AuditEvents.QuarantineReleased, grantId => broker.ReleaseQuarantinedAsync(grantId, id, cancellationToken), cancellationToken))
        {
            throw new ResourceNotFoundException("quarantined message");
        }
    }

    public Task DeleteAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken) =>
        ChangeAsync(scope, accountId, id, AuditEvents.QuarantineDeleted, grantId => broker.DeleteQuarantinedAsync(grantId, id, cancellationToken), cancellationToken);

    /// <returns>False if there is no such message, or not any more.</returns>
    private async Task<bool> ChangeAsync(PrincipalScope scope, Guid accountId, int id, string name, Func<string, Task<bool>> change, CancellationToken cancellationToken)
    {
        var (account, grantId) = await FindAsync(scope, accountId, cancellationToken);
        if (!await AskAsync(() => change(grantId)))
        {
            return false;
        }

        // Whoever looks for the way of a harmful message has to find who let it in.
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, PrincipalId: account.PrincipalId, AccountId: account.AccountId, Detail: $"{id}"));
        await transaction.CommitAsync(CancellationToken.None);
        return true;
    }

    private async Task<(AccountScope Account, string GrantId)> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
        return account.BackEndId != servers.Own.Id || !servers.Own.Mailcow.ShowsQuarantine ? throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount)
            : (account.Scope, (await passwords.FindAsync(account.Scope, cancellationToken))?.GrantId ?? throw new RequestRefusedException(ProblemCodes.AccessEnded));
    }

    private static async Task<T> AskAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return await ask();
        }
        catch (BrokerUnavailableException exception)
        {
            throw new BackEndUnavailableException("mailcow's quarantine did not answer.", exception);
        }
    }
}
