using System.Security.Cryptography;
using Cowlook.Contracts;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Services.Compose;

internal sealed partial class ReceiptService(
    IMessageRepository messages, IMessageListService lists, IMessageContentService contents, ReceiptFinder finder, ISenderService senders, IAccountRepository accounts,
    IBackEndCredentialProvider credentials, RefusedCredentials refusals, IMailTransport transport, IMessageComposer composer, IMailboxEngine engine, ComposeFiles files,
    IStringLocalizer<QuoteTexts> texts, TimeProvider clock, ILogger<ReceiptService> logger) : IReceiptService
{
    public async Task AnswerAsync(PrincipalScope scope, Guid messageId, ReceiptAnswer answer, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, messageId, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = (await contents.OpenRawAsync(scope, messageId, cancellationToken)).Content;
        var headers = await RawHeaders.ReadAsync(raw, cancellationToken);
        if (await finder.FindAsync(scope, detail, headers, cancellationToken) is not { } request)
        {
            // It has its answer already, perhaps from another program.
            return;
        }

        if (answer is { Send: true, IsAutomatic: true } && !request.IsFromSender)
        {
            throw new RequestRefusedException(ProblemCodes.BadRequest, "A receipt to somebody else than the sender needs a question.");
        }

        // Marked before it leaves, because two receipts are worse than none.
        var target = await messages.ListTargetsAsync(scope, [new(messageId)], cancellationToken) is [var found] ? found : throw new ResourceNotFoundException("message");
        await MarkAsync(target, new(Added: [ReceiptFinder.Answered]));
        if (!answer.Send)
        {
            return;
        }

        try
        {
            await SendAsync(scope, target.Account, messageId, request, headers, answer, cancellationToken);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogFailure(exception.Message);
            await MarkAsync(target, new(Removed: [ReceiptFinder.Answered]));
            throw;
        }
    }

    private async Task SendAsync(PrincipalScope scope, AccountScope account, Guid messageId, ReceiptRequest request, IReadOnlyDictionary<string, string> headers, ReceiptAnswer answer, CancellationToken cancellationToken)
    {
        var original = await messages.FindDetailAsync(scope, new(messageId), cancellationToken) ?? throw new ResourceNotFoundException("message");
        var mailbox = (await accounts.ListAsync(scope, cancellationToken)).Single(item => item.Id == account.AccountId).Address;
        var own = (await senders.GetOptionsAsync(scope, cancellationToken)).Identities.Where(identity => identity.AccountId == account.AccountId.Value && !AddressPattern.IsPattern(identity.Address))
            .OrderByDescending(identity => identity.IsDefault).ToArray();

        // From the address that was written to, as for an answer.
        var from = own.First(identity => identity.Address.Equals(
            ReplyPlan.Create("reply", original, [.. own.Select(identity => identity.Address)], mailbox, DraftService.FindDelivery(headers, mailbox)).From, StringComparison.OrdinalIgnoreCase));
        var credential = await credentials.FindAsync(account, cancellationToken) ?? throw new RequestRefusedException(ProblemCodes.AccessEnded);
        if (!await refusals.MayTryAsync(account, credential.GrantId, cancellationToken))
        {
            throw new BackEndUnavailableException("The access to the mailbox is being checked.");
        }

        var subject = original.Message.Subject ?? "";
        var (title, text) = PersonLanguage.Use(answer.Language, _ => (texts["ReceiptSubject", subject].Value, texts["ReceiptText", from.Address, subject].Value));
        await using var message = files.CreateTemporary();
        await composer.ComposeReceiptAsync(new(new(from.DisplayName, from.Address), new(request.Asker.Name, request.Asker.Address), title, CreateMessageId(from.Address), clock.GetUtcNow(), text,
            original.InternetMessageId, answer.IsAutomatic), message, cancellationToken);
        message.Position = 0;
        var result = await transport.SubmitAsync(credential, new(from.Address, [request.Asker.Address], message, message.Length), () => Task.CompletedTask, CancellationToken.None);
        switch (result.Outcome)
        {
            case SubmissionOutcome.Accepted or SubmissionOutcome.Unknown:
                break;
            case SubmissionOutcome.Refused:
                throw new RequestRefusedException(result.Problem switch
                {
                    SubmissionProblem.SenderRefused => ProblemCodes.SenderDenied,
                    SubmissionProblem.RecipientRefused => ProblemCodes.RecipientRefused,
                    _ => ProblemCodes.MessageRefused
                }, result.Reply);
            default:
                throw new BackEndUnavailableException(result.Reply);
        }
    }

    private static string CreateMessageId(string address) =>
        $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}@{address[(address.LastIndexOf('@') + 1)..].ToLowerInvariant()}";

    private Task<bool> MarkAsync(MessageTargetDto target, MarkChange mark) => engine.RunAsync(target.Account, JobPriority.Command, async (store, services) =>
    {
        await store.ChangeMarksAsync(new(target.Path, target.UidValidity, [target.Uid]), mark, CancellationToken.None);
        await MessageActionService.StoreAsync(services, target.Account, [target.FolderId],
            change => services.GetRequiredService<IMessageRepository>().ChangeMarksAsync(target.Account, target.FolderId, [target.Uid], mark, change, CancellationToken.None), CancellationToken.None);
        return true;
    }, CancellationToken.None);

    [LoggerMessage(790, LogLevel.Information, "A receipt was not sent: {Reason}")]
    private partial void LogFailure(string reason);
}
