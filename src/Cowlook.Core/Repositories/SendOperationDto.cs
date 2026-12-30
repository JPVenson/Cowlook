using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>One message on its way out (architecture/07, section 8).</summary>
/// <param name="State">See <see cref="SendStates"/>.</param>
/// <param name="Stage">See <see cref="SendStages"/>, while it runs.</param>
/// <param name="InternetMessageId">Chosen when it was queued, and the same for every attempt.</param>
/// <param name="Deadline">After this time nobody tries any more.</param>
/// <param name="NextAttemptAt">When the worker looks at it next. Null if it is over or needs a decision.</param>
/// <param name="DataStartedAt">Set before the first byte leaves. A crash after this moment leaves an unknown outcome.</param>
/// <param name="BccHeader">Belongs only into the copy in the Sent folder.</param>
/// <param name="Problem">A problem code of the API.</param>
/// <param name="Detail">What the server said.</param>
/// <param name="PartOf">
/// The operation this one belongs to: it is the copy for one hidden recipient of an encrypted message, and leaves after the message itself.
/// Until then it is scheduled and has no next attempt.
/// </param>
public sealed record SendOperationDto(
    Guid Id,
    AccountId AccountId,
    Guid DraftId,
    string State,
    string? Stage,
    string FromAddress,
    string Subject,
    IReadOnlyList<string> Recipients,
    string InternetMessageId,
    DateTimeOffset NotBefore,
    DateTimeOffset Deadline,
    DateTimeOffset? NextAttemptAt,
    int Attempts,
    DateTimeOffset? DataStartedAt,
    string? BccHeader,
    string? Problem,
    string? Detail,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    Guid? PartOf = null)
{
    /// <summary>It waits for the message it belongs to.</summary>
    public bool IsHeld => PartOf is not null && State == SendStates.Scheduled && NextAttemptAt is null;
}
