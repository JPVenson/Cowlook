namespace Cowlook.Core.Cryptography;

/// <summary>A key of the person who reads or writes.</summary>
/// <param name="Secret">Null while it is locked.</param>
public sealed record OwnKey(Guid Id, string Kind, ReadOnlyMemory<byte> PublicData, ReadOnlyMemory<byte>? Secret);
