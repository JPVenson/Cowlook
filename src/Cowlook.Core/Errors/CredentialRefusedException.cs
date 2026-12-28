namespace Cowlook.Core.Errors;

public sealed class CredentialRefusedException(string message, Exception? inner = null) : Exception(message, inner);
