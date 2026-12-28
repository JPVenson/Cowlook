namespace Cowlook.Providers.Mailcow.Api;

/// <summary>mailcow does not accept the API key, the address of the broker, or the OAuth2 client.</summary>
internal sealed class MailcowRefusedException(string message) : Exception(message);
