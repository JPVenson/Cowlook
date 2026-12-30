using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What the server clears away once a day in one mailbox, and who sends newsletters there.</summary>
public interface ICleanUpService
{
    event Action? Changed;

    /// <summary>Null until they were read.</summary>
    IReadOnlyList<CleanUp>? Items { get; }

    /// <summary>Null until they were read.</summary>
    IReadOnlyList<Newsletter>? Newsletters { get; }

    /// <summary>Why the last request was refused: a code of <see cref="ProblemCodes"/>, or empty if there was no answer. Null if it was not.</summary>
    string? Problem { get; }

    Task LoadAsync(Guid accountId);

    Task LoadNewslettersAsync(Guid accountId);

    Task<bool> AddAsync(Guid accountId, CleanUpRequest request);

    Task<bool> DeleteAsync(Guid accountId, Guid id);

    /// <summary>How a newsletter wants to be left. The newest message says it.</summary>
    /// <returns>Null if it does not say so, or cannot be read now.</returns>
    Task<UnsubscribeOption?> FindWayOutAsync(Newsletter newsletter);
}
