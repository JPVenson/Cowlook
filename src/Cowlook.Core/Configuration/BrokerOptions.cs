namespace Cowlook.Core.Configuration;

/// <param name="TokenFile">The secret server and broker share.</param>
public sealed record BrokerOptions(Uri Address, SecretFile TokenFile);
