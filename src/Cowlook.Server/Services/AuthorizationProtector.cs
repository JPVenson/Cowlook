using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services;

/// <summary>For the proof that belongs to a consent under way (RFC 7636).</summary>
internal sealed class AuthorizationProtector(IDataProtectionProvider protection) : SecretProtector(protection, "Cowlook.Authorization.v1");
