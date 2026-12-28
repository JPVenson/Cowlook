namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Keys of calendars and entries that are not at the account's own server: the source, and then the key that the source knows. A key
/// of the own server is a path and begins with a slash, so nothing is mixed up.
/// </summary>
internal static class CalendarSourceKey
{
    private const string Start = "source/";
    private const int IdLength = 36;

    public static string PrefixOf(Guid source) => $"{Start}{source:D}";

    public static Guid? FindSource(string key) =>
        key.StartsWith(Start, StringComparison.Ordinal) && key.Length > Start.Length + IdLength && Guid.TryParseExact(key.AsSpan(Start.Length, IdLength), "D", out var id) ? id : null;

    /// <summary>What the source itself calls it.</summary>
    public static string InnerOf(string key) => key[(Start.Length + IdLength)..];
}
