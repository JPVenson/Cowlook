namespace Cowlook.Core.Repositories;

/// <summary>Somebody who was sent to mailcow or another provider to sign in and has not come back yet.</summary>
/// <param name="ReturnPath">A path of this application.</param>
/// <param name="CorrelationHash">Hash of the cookie that ties the answer to the browser that asked.</param>
/// <param name="PrincipalId">Who wants to add a mailbox. Null for a sign-in to cowlook itself, which belongs to nobody yet.</param>
/// <param name="AccountId">The added account the person agrees anew for. Null for another one.</param>
/// <param name="ProtectedVerifier">Encrypted. Only who has it can use the code that comes back (RFC 7636).</param>
public sealed record PendingAuthorizationDto(
    string BackEndId, string ReturnPath, bool IsSharedComputer, ReadOnlyMemory<byte> CorrelationHash, DateTimeOffset ExpiresAt,
    Guid? PrincipalId = null, Guid? AccountId = null, byte[]? ProtectedVerifier = null);
