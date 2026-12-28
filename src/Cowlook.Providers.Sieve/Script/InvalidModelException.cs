namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// The model contains something no script can be generated from. Validation keeps this from users; a manipulated script
/// can still contain it.
/// </summary>
internal sealed class InvalidModelException(string message) : Exception(message);
