using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

/// <summary>Turns a draft into the message that leaves, or into its copy in the Drafts folder.</summary>
internal sealed class MessageBuilder(
    IMessageComposer composer, IPlainTextConverter plain, IMessageContentService contents, IIdentityRepository identities, ComposeFiles files, MailServers servers, HostingOptions hosting,
    IAccountRepository accounts)
{
    /// <exception cref="RequestRefusedException">A file is gone, or an address is none.</exception>
    public async Task<ComposedMessage> BuildAsync(
        AccountScope account, DraftDto draft, string messageId, DateTimeOffset date, Stream target, CancellationToken cancellationToken)
    {
        var scope = new PrincipalScope(account.PrincipalId);
        var owner = (await accounts.ListAsync(scope, cancellationToken)).Single(item => item.Id == account.AccountId);
        var mailbox = owner.Address;
        var replyTo = AddressPattern.Choose((await identities.ListAsync(scope, cancellationToken)).Where(identity => identity.AccountId == account.AccountId),
            identity => (identity.Address, identity.Origin), draft.From.Address)?.ReplyTo;
        try
        {
            return await composer.ComposeAsync(new OutgoingMessage
            {
                From = new(draft.From.Name, draft.From.Address),
                Sender = servers.Find(owner.BackEndId) is { Identities.AddSenderHeader: true } && !draft.From.Address.Equals(mailbox, StringComparison.OrdinalIgnoreCase) ? new(null, mailbox) : null,
                ReplyTo = draft.ReplyTo.Count != 0 ? [.. draft.ReplyTo.Select(address => new OutgoingAddress(address.Name, address.Address))] : replyTo is null || replyTo.Equals(draft.From.Address, StringComparison.OrdinalIgnoreCase) ? [] : [new(null, replyTo)],
                To = [.. draft.To.Select(address => new OutgoingAddress(address.Name, address.Address))],
                Cc = [.. draft.Cc.Select(address => new OutgoingAddress(address.Name, address.Address))],
                Bcc = [.. draft.Bcc.Select(address => new OutgoingAddress(address.Name, address.Address))],
                Subject = draft.Subject,
                MessageId = messageId,
                Date = date,
                Importance = draft.Importance switch { > 0 => OutgoingImportance.High, < 0 => OutgoingImportance.Low, _ => OutgoingImportance.Normal },
                HtmlBody = draft.IsPlainText ? null : draft.Html,
                TextBody = draft.IsPlainText ? plain.ToText(draft.Html) : null,
                InReplyTo = draft.InReplyTo,
                References = draft.References,
                RequestsReceipt = draft.RequestsReceipt,
                Calendar = draft.Proposal is { } proposal ? new("COUNTER", proposal) : null,
                Attachments = [.. DraftService.FilesOf(draft).Where(attachment => attachment.ContentId is null || draft.Html.Contains($"{attachment.Id:N}", StringComparison.Ordinal))
                    .Select(attachment => new OutgoingAttachment(attachment.Name, attachment.MediaType, token => OpenAsync(scope, draft, attachment, token)) { ContentId = attachment.ContentId })]
            }, new OutgoingHtmlOptions { PublicUrl = hosting.PublicUrl.AbsoluteUri }, target, cancellationToken);
        }
        catch (ComposeException exception)
        {
            throw new RequestRefusedException(ProblemCodes.MessageRefused, exception.Message);
        }
        catch (ResourceNotFoundException)
        {
            throw new RequestRefusedException(ProblemCodes.AttachmentUnavailable);
        }
    }

    private async Task<Stream> OpenAsync(PrincipalScope scope, DraftDto draft, DraftAttachmentDto attachment, CancellationToken cancellationToken)
    {
        if (attachment is not { SourceId: { } source, SourcePart: { } part })
        {
            var path = files.PathOfAttachment(draft.AccountId, attachment.Id);
            return File.Exists(path) ? ComposeFiles.Open(path) : throw new ResourceNotFoundException("attachment");
        }

        // The composer needs to go back in what it reads, and a decoded part cannot.
        var file = await contents.OpenPartAsync(scope, source.Value, part, cancellationToken);
        await using var content = file.Content;
        Stream copy = file.IsSecret ? new MemoryStream() : files.CreateTemporary();
        await content.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;
        return copy;
    }
}
