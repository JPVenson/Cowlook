using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services;

internal sealed class QuarantineService(OwnMailbox mailbox, IBroker broker, IMessageReader reader, RenderPool renderer, HostingOptions hosting) : IQuarantineService
{
    public async Task<QuarantineList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, options => options.ShowsQuarantine, cancellationToken);
        return new([.. (await OwnMailbox.AskAsync(() => broker.ListQuarantineAsync(grantId, cancellationToken)))
            .Select(item => new QuarantineItem(item.Id, item.Sender, item.Subject, item.HeldAt, item.Score, item.HasVirus ? "virus" : item.IsRejected ? "rejected" : "junk", !item.HasVirus))]);
    }

    public async Task<QuarantinePreview> PreviewAsync(PrincipalScope scope, Guid accountId, int id, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, options => options.ShowsQuarantine, cancellationToken);
        var content = await OwnMailbox.AskAsync(() => broker.ReadQuarantinedAsync(grantId, id, cancellationToken)) ?? throw new ResourceNotFoundException("quarantined message");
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
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, options => options.ShowsQuarantine, cancellationToken);
        if (!await OwnMailbox.AskAsync(() => change(grantId)))
        {
            return false;
        }

        // Whoever looks for the way of a harmful message has to find who let it in.
        await mailbox.NoteAsync(account, name, $"{id}");
        return true;
    }
}
