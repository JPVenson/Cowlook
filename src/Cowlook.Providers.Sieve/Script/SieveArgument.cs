namespace Cowlook.Providers.Sieve.Script;

/// <summary>One of the three is set.</summary>
/// <param name="Tag">In lower case and with its colon.</param>
/// <param name="Texts">A single text is a list of one.</param>
internal sealed record SieveArgument(string? Tag = null, long? Number = null, IReadOnlyList<string>? Texts = null);
