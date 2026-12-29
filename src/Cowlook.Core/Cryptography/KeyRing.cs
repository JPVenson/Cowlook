namespace Cowlook.Core.Cryptography;

/// <summary>The keys at hand for one message.</summary>
/// <param name="Own">Locked ones too, so that the answer can say which one is needed.</param>
/// <param name="OthersAsync">Public OpenPGP keys of other people by the id of a key in them, for checking a signature.</param>
public sealed record KeyRing(IReadOnlyList<OwnKey> Own, Func<long, CancellationToken, Task<ReadOnlyMemory<byte>?>> OthersAsync);
