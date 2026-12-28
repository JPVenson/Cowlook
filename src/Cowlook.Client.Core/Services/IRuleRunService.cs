using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Does with mail that is already there what a rule does with new mail (specs/ui-04, section 8.12).</summary>
public interface IRuleRunService
{
    /// <summary>Counts, and changes nothing.</summary>
    /// <returns>What was found, or the code of the problem.</returns>
    Task<(RuleMatches? Matches, string? Problem)> FindAsync(Guid accountId, Guid ruleId, Guid folderId);

    /// <summary>Carries out the actions in small steps. Nothing is sent on, and nothing is deleted for good.</summary>
    /// <param name="folders">To find the trash.</param>
    /// <param name="progress">How many messages are done.</param>
    /// <param name="stopToken">Ends it after the step that is under way.</param>
    /// <returns>The code of the problem that ended it, or null.</returns>
    Task<string?> RunAsync(RuleEntry rule, FolderSummary source, IReadOnlyList<Guid> messageIds, IReadOnlyList<FolderSummary> folders, Action<int> progress, CancellationToken stopToken);
}
