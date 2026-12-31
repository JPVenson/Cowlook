using System.Text.Json;

namespace Cowlook.Rendering.Tests;

/// <summary>
/// Attacks on the rendering pipeline, written for these tests from the HTML and CSS specifications and from published classes
/// of bypasses. Each one is a whole message body. They are in a file, because tests/browser/hostile.cjs opens the same ones in real browsers.
/// </summary>
internal static class HostileMarkup
{
    private static readonly Dictionary<string, string[]> Corpus =
        JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "hostile-markup.json")))!;

    public static readonly string[] Styles = Corpus["styles"];

    public static IEnumerable<string> All => Corpus.Values.SelectMany(markup => markup);
}
