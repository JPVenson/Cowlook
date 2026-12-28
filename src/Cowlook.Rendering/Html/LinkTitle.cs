namespace Cowlook.Rendering.Html;

/// <summary>The tooltip of a link. A long address keeps its beginning, where the host is.</summary>
internal static class LinkTitle
{
    public const int MaxLength = 300;

    public static string Shorten(string address) => string.Concat(address.AsSpan(0, MaxLength), "...");
}
