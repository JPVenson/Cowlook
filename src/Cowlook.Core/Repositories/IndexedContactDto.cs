using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Id">The id it has or is meant to get. Null keeps the one that is stored for the key, or makes a new one.</param>
/// <param name="Summary">Null for a card that cannot be read. It is kept, but not shown.</param>
public sealed record IndexedContactDto(ContactId? Id, string RemoteKey, string? RemoteVersion, string Raw, string? Uid, ContactSummaryDto? Summary);
