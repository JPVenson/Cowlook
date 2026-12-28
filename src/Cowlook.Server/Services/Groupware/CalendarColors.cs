namespace Cowlook.Server.Services.Groupware;

internal static class CalendarColors
{
    /// <summary>The colours a calendar without one gets, in this order (ui-01, section 4.2): blue, green, magenta, teal, orange and so on.</summary>
    private static readonly string[] Palette =
    [
        "#0078D4", "#107C10", "#BF0077", "#038387", "#F7630C", "#5C2E91", "#A4262C", "#0099BC", "#B146C2", "#8E562E", "#0027B4", "#00CC6A",
        "#D13438", "#69797E", "#FDE300"
    ];

    /// <summary>The first one nobody has yet.</summary>
    public static string Choose(IReadOnlyCollection<string> used) =>
        Palette.FirstOrDefault(color => !used.Contains(color, StringComparer.OrdinalIgnoreCase)) ?? Palette[used.Count % Palette.Length];
}
