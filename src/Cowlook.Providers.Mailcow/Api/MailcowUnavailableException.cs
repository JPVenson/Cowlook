namespace Cowlook.Providers.Mailcow.Api;

/// <summary>mailcow did not answer, or not in a way that can be understood.</summary>
internal sealed class MailcowUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
