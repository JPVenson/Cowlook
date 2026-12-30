namespace Cowlook.Contracts;

/// <summary>What is known about the signature and the encryption of a message.</summary>
/// <param name="Kind"><c>smime</c> or <c>openpgp</c>.</param>
/// <param name="Encryption"><c>none</c>, <c>opened</c>, <c>locked</c>, <c>noKey</c> or <c>failed</c>.</param>
/// <param name="KeyIds">Own keys that would open it and are locked.</param>
/// <param name="Subject">The subject the sender has protected, if everybody else saw another one on the way.</param>
/// <param name="BringsKey">There is a key of the sender in the message that the person does not have yet.</param>
public sealed record MessageProtection(string Kind, string Encryption, IReadOnlyList<SignatureNotice> Signatures, IReadOnlyList<Guid> KeyIds, string? Subject, bool BringsKey = false);
