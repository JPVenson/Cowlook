using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Added">Messages the store did not have before.</param>
/// <param name="HasVisibleChange">Whether a list could look different now.</param>
/// <param name="KnownCount">How many messages of the folder the store has now.</param>
public sealed record AppliedStepDto(IReadOnlyList<MessageId> Added, bool HasVisibleChange, int KnownCount);
