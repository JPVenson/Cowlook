using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services;

/// <summary>For passwords of accounts people have added.</summary>
internal sealed class AccountPasswordProtector(IDataProtectionProvider protection) : SecretProtector(protection, "Cowlook.Credential.Durable.v1");
