namespace Cowlook.Core.Repositories;

/// <summary>A key its owner lets everybody find.</summary>
/// <param name="Addresses">The mailboxes of the owner on the own server, now. A key is given out for one of these only.</param>
public sealed record PublishedKeyDto(byte[] PublicData, IReadOnlyList<string> Addresses);
