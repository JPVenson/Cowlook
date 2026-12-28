using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="GrantId">Names the app password towards the broker.</param>
/// <param name="ProtectedSecret">Encrypted with the key ring. Empty if nothing may use it any more.</param>
/// <param name="IsWithdrawn">Whether the owner has ended all access. It then waits only to be released.</param>
public sealed record AppPasswordDto(
    string GrantId, AccountScope Account, byte[] ProtectedSecret, DateTimeOffset CreatedAt, bool IsWithdrawn = false);
