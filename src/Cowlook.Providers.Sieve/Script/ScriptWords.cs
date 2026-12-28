using System.Text;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>Looks for words in scripts of other programs. That is all cowlook learns about them (D-109).</summary>
internal static class ScriptWords
{
    public static ScriptFindings Find(ReadOnlySpan<byte> script)
    {
        // Latin-1 keeps one character per byte, so no broken encoding can hide a word.
        var text = Encoding.Latin1.GetString(script);
        bool Contains(string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
        return (Contains("vacation") ? ScriptFindings.Vacation : 0)
            | (Contains("redirect") ? ScriptFindings.Redirect : 0)
            | (Contains("notify") ? ScriptFindings.Notify : 0);
    }
}
