using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class RuleRunService(IFilterRepository filters, IMailRepository mail, ClientSession session) : IRuleRunService
{
    private const int StepSize = 200;

    public async Task<(RuleMatches? Matches, string? Problem)> FindAsync(Guid accountId, Guid ruleId, Guid folderId)
    {
        try
        {
            return (await filters.FindMatchesAsync(accountId, new(ruleId, folderId), session.Lifetime), null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            return (null, Take(exception));
        }
    }

    public async Task<string?> RunAsync(
        RuleEntry rule, FolderSummary source, IReadOnlyList<Guid> messageIds, IReadOnlyList<FolderSummary> folders, Action<int> progress, CancellationToken stopToken)
    {
        var actions = ActionsOf(rule, source, folders);
        var done = 0;
        foreach (var step in actions.Count == 0 ? [] : messageIds.Chunk(StepSize))
        {
            if (stopToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                foreach (var action in actions)
                {
                    await mail.ApplyAsync(new(new(MessageIds: step, SourceFolderId: source.Id), action), session.Lifetime);
                }
            }
            catch (Exception exception) when (RequestFailure.Matches(exception))
            {
                return Take(exception);
            }

            progress(done += step.Length);
        }

        return null;
    }

    /// <summary>In the order in which nothing gets lost: a message that has moved cannot be copied or marked from here any more.</summary>
    public static IReadOnlyList<MessageAction> ActionsOf(RuleEntry rule, FolderSummary source, IReadOnlyList<FolderSummary> folders)
    {
        var trash = folders.FirstOrDefault(folder => folder.Role == "trash" && folder.AccountId == source.AccountId);
        return
        [
            .. rule.Actions.Where(action => action.Type == RuleActionTypes.CopyToFolder && action.FolderId != source.Id).Select(action => new MessageAction("copy", FolderId: action.FolderId)),
            .. rule.Actions.Where(action => action.Type == RuleActionTypes.MarkAsRead).Select(_ => new MessageAction("setRead", Value: true)),
            .. rule.Actions.Where(action => action.Type == RuleActionTypes.Flag).Select(_ => new MessageAction("setFlagged", Value: true)),
            .. rule.Actions.Where(action => action.Type == RuleActionTypes.Categorize).Select(action => new MessageAction("categorize", Value: true, Category: action.Category)),
            .. rule.Actions.Select(action => action.Type switch
            {
                RuleActionTypes.MoveToFolder when action.FolderId != source.Id => new MessageAction("move", FolderId: action.FolderId),

                // To delete in the junk folder would be for good.
                RuleActionTypes.Delete when source.Role != "trash" => trash is null ? new MessageAction("delete") : new MessageAction("move", FolderId: trash.Id),
                RuleActionTypes.MarkAsJunk when source.Role != "junk" => new MessageAction("markJunk"),
                _ => null
            }).OfType<MessageAction>().Take(1)
        ];
    }

    private string Take(Exception exception)
    {
        session.EndIfRefused(exception);
        return (exception as ApiException)?.Problem?.Code ?? SharingService.NoAnswer;
    }
}
