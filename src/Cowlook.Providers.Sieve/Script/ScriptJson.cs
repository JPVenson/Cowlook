using System.Text.Encodings.Web;
using System.Text.Json;

namespace Cowlook.Providers.Sieve.Script;

internal static class ScriptJson
{
    /// <summary>Leaves readable what needs no escape. <see cref="SieveGenerator"/> escapes everything outside ASCII itself.</summary>
    public static ScriptJsonContext Context { get; } =
        new(new JsonSerializerOptions(ScriptJsonContext.Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
