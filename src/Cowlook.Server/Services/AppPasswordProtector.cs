using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services;

/// <summary>For the temporary app passwords.</summary>
internal sealed class AppPasswordProtector(IDataProtectionProvider protection) : SecretProtector(protection, "Cowlook.Credential.AppPassword.v1");
