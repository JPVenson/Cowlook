namespace Cowlook.Rendering.Text;

/// <summary>Encodes text for markup in the same form in which a tree is written, so that nothing changes on the way.</summary>
internal static class HtmlText
{
    public static string Encode(string text) => text.Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    public static string EncodeAttribute(string text) => Encode(text).Replace("\"", "&quot;", StringComparison.Ordinal);
}
