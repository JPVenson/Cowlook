using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>
/// Fictional messages for the development preview. They live in memory, and each account has its own copy.
/// Real messages arrive with the mail store of WP-109 and get a repository of their own.
/// </summary>
public interface IDevelopmentMailboxRepository
{
    FolderCountsDto Count(AccountId accountId, string role);

    IReadOnlyList<DevelopmentMessageDto> Query(AccountId accountId, string role, string search, string filter);

    DevelopmentActionDto Apply(AccountId accountId, string role, IReadOnlyCollection<Guid> messageIds, string action);

    /// <returns>The number of restored messages. Zero for a token that is unknown, expired or of another account.</returns>
    int Undo(AccountId accountId, string undoToken);
}
