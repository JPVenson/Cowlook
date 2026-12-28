using System.Text.Json.Serialization;

namespace Cowlook.Providers.Sieve.Script;

/// <param name="Version">Of the generator. It rises with every change of what is generated.</param>
internal sealed record ScriptHeader([property: JsonPropertyName("v")] int Version);
