using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class FilingService(IMailRepository repository, IMailService mail, IFilterService filters, ClientSession session) : IFilingService
{
    /// <summary>How many of the latest ids a message names are kept beside the first. Programs that shorten the list keep these.</summary>
    private const int LatestIds = 2;
    private const int MostRead = 20;

    public bool IsIgnored(MessageDetail message) =>
        filters.AccountId == message.Summary.AccountId && filters.Rules?.Items.Where(FilingRules.Ignores).SelectMany(FilingRules.IdsOf).ToHashSet(StringComparer.Ordinal) is { Count: > 0 } ignored
        && AllIdsOf(message).Any(ignored.Contains);

    public async Task<bool> IgnoreAsync(MessageSummary message, string ruleName)
    {
        if (await ReadAsync(message) is not var (detail, conversation))
        {
            return false;
        }

        // An answer names what it answers and, as a rule, the first message, so these few find everything that follows.
        var all = AllIdsOf(detail);
        string[] ids = [.. all.Take(1).Concat(all.Skip(1).TakeLast(LatestIds + 1))];
        filters.SelectAccount(message.AccountId);
        if (ids.Length == 0 || !await filters.IgnoreAsync(ids, ruleName))
        {
            return false;
        }

        await mail.ApplyToMessagesAsync([.. conversation.Where(other => RoleOf(other) is not ("sent" or "drafts" or "trash" or "junk"))], new("delete"));
        return true;
    }

    public async Task<bool> StopIgnoringAsync(MessageSummary message)
    {
        if (await ReadAsync(message) is not var (detail, conversation))
        {
            return false;
        }

        // Somebody may have ignored it at another message, whose own id nobody else names.
        var ids = AllIdsOf(detail).ToHashSet(StringComparer.Ordinal);
        foreach (var other in conversation.Where(other => other.Id != message.Id).OrderByDescending(other => other.ReceivedAt).Take(MostRead))
        {
            ids.UnionWith(await ReadAsync(other) is var (found, _) ? AllIdsOf(found) : []);
        }

        filters.SelectAccount(message.AccountId);
        if (!await filters.StopIgnoringAsync(ids))
        {
            return false;
        }

        if (mail.Folders.FirstOrDefault(folder => folder.AccountId == message.AccountId && folder.Role == "inbox") is { } inbox)
        {
            await mail.ApplyToMessagesAsync([.. conversation.Where(other => RoleOf(other) == "trash")], new("move", FolderId: inbox.Id));
        }

        return true;
    }

    public async Task<bool> AlwaysMoveAsync(MessageSummary message, Guid folderId, string ruleName)
    {
        filters.SelectAccount(message.AccountId);
        if (message.From is not { } sender || !await filters.MoveSenderAsync(sender.Address, folderId, ruleName))
        {
            return false;
        }

        if (message.FolderId != folderId)
        {
            await mail.SweepAsync(sender.Address, new("move", FolderId: folderId), keepsLatest: false, olderThan: null, message.FolderId);
        }

        return true;
    }

    /// <summary>The first message of the conversation comes first, this one last.</summary>
    private static string[] AllIdsOf(MessageDetail message) =>
        [.. FilingRules.Clean(message.InternetMessageId is { } own ? message.References.Append(own) : message.References).Distinct(StringComparer.Ordinal)];

    private string? RoleOf(MessageSummary message) => mail.Folders.FirstOrDefault(folder => folder.Id == message.FolderId)?.Role;

    private async Task<(MessageDetail Message, IReadOnlyList<MessageSummary> Conversation)?> ReadAsync(MessageSummary message)
    {
        try
        {
            var detail = await repository.GetAsync(message.Id, session.Lifetime);
            return (detail, (await repository.GetThreadAsync(message.ThreadId, session.Lifetime)).Messages);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            return null;
        }
    }
}
