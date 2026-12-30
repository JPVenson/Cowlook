using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Groupware;

/// <summary>For the secret in the address of a published calendar.</summary>
internal sealed class PublicationProtector(IDataProtectionProvider protection) : SecretProtector(protection, "Cowlook.Publication.v1");
