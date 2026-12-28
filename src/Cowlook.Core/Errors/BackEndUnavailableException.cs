namespace Cowlook.Core.Errors;

/// <summary>A mail server does not answer, or broke off. The same call may work a moment later.</summary>
public sealed class BackEndUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
