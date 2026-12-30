namespace Cowlook.Contracts;

/// <param name="State">
/// One of <c>scheduled</c>, <c>running</c>, <c>waiting</c>, <c>done</c>, <c>failed</c>, <c>unknown</c>, <c>canceled</c>.
/// </param>
/// <param name="NotBefore">When it leaves, while it is scheduled or waiting.</param>
/// <param name="Problem">A code of <see cref="ProblemCodes"/> for the text the person reads.</param>
/// <param name="Detail">What the mail server said.</param>
/// <param name="Warnings">Constants of <see cref="OutboxWarnings"/>.</param>
/// <param name="HasMessage">The message as it left, or was to leave, can be downloaded.</param>
/// <param name="IsHiddenCopy">The copy of an encrypted message for one hidden recipient. The message itself has left, so there is no draft to return to.</param>
public sealed record OutboxItem(
    Guid Id,
    Guid AccountId,
    Guid DraftId,
    string State,
    DateTimeOffset? NotBefore,
    string Subject,
    string From,
    IReadOnlyList<string> Recipients,
    bool IsCancellable,
    string? Problem,
    string? Detail,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    bool HasMessage = false,
    bool IsHiddenCopy = false);
