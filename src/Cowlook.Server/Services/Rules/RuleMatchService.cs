using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Rules;

internal sealed class RuleMatchService(
    IMailboxFilterService rules, IAccountRepository accounts, IFolderRepository folders, IMessageRepository messages, AccountFilters filters, FilterContextReader contexts,
    IMailboxEngine engine, TimeProvider clock) : IRuleMatchService
{
    private const int MaxIds = 10_000;

    /// <summary>Everything else on the connection waits meanwhile.</summary>
    private static readonly TimeSpan LongestSearch = TimeSpan.FromSeconds(20);

    public async Task<RuleMatches> FindAsync(PrincipalScope scope, Guid accountId, RuleMatchRequest request, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
        var entry = (await rules.GetRulesAsync(scope, accountId, refresh: false, cancellationToken)).Items.FirstOrDefault(rule => rule.Id == request.RuleId)
            ?? throw new ResourceNotFoundException("rule");
        var folder = await folders.FindAsync(scope, new(request.FolderId), cancellationToken) is { IsSelectable: true } known && known.AccountId == account.Id
            ? known : throw new ResourceNotFoundException("folder");
        var rule = FilterMapping.ToRule(entry);
        var found = await SearchAsync(account.Scope, folder, RuleMatcher.SearchesOf(rule), cancellationToken);

        // Read after the search, so that nothing is taken for searched that came later.
        var facts = await messages.ListFactsAsync(scope, folder.Id, cancellationToken);
        var matcher = new RuleMatcher(rule, await ReadOwnAddressesAsync(account, cancellationToken), found);
        var matches = facts.Where(matcher.Matches).ToList();
        return new(facts.Count, matches.Count, [.. matches.Take(MaxIds).Select(message => message.Id.Value)], folder.Cursor is { IsComplete: true });
    }

    /// <summary>What is known about a filter changes only while somebody has its turn.</summary>
    private async Task<OwnAddresses> ReadOwnAddressesAsync(AccountDto account, CancellationToken cancellationToken)
    {
        var filter = filters.Get(account.Scope);
        await filter.Turn.WaitAsync(cancellationToken);
        try
        {
            return (await contexts.ReadAsync(account, filter, cancellationToken)).OwnAddresses;
        }
        finally
        {
            filter.Turn.Release();
        }
    }

    private async Task<IReadOnlyDictionary<RuleSearch, IReadOnlySet<long>>> SearchAsync(
        AccountScope account, FolderDto folder, IReadOnlyList<RuleSearch> searches, CancellationToken cancellationToken)
    {
        var found = new Dictionary<RuleSearch, IReadOnlySet<long>>();
        if (searches.Count != 0)
        {
            await engine.RunAsync(account, JobPriority.Interactive, async (store, _) =>
            {
                var start = clock.GetTimestamp();
                foreach (var search in searches)
                {
                    if (clock.GetElapsedTime(start) > LongestSearch)
                    {
                        throw new BackEndUnavailableException("The mail server needs too long to search this folder.");
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    found.Add(search, (await store.SearchPartAsync(folder.Path, search.Header, search.Text, cancellationToken)).ToHashSet());
                }

                return true;
            }, cancellationToken);
        }

        return found;
    }
}
