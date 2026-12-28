namespace Cowlook.Core.Repositories;

/// <summary>Somebody who was sent to mailcow to sign in and has not come back yet.</summary>
/// <param name="ReturnPath">A path of this application.</param>
/// <param name="CorrelationHash">Hash of the cookie that ties the answer to the browser that asked.</param>
public sealed record PendingAuthorizationDto(
    string BackEndId, string ReturnPath, bool IsSharedComputer, ReadOnlyMemory<byte> CorrelationHash, DateTimeOffset ExpiresAt);
