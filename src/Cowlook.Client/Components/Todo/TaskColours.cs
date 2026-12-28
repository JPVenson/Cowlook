namespace Cowlook.Client.Components.Todo;

/// <summary>The palette for lists (specs/ui-01, section 4.2), in the order of the menu. Other programs show the same colour.</summary>
internal static class TaskColours
{
    public static readonly IReadOnlyList<(string Key, string Colour)> All =
    [
        ("burgundy", "#a4262c"), ("red", "#d13438"), ("orange", "#f7630c"), ("yellow", "#fde300"), ("brown", "#8e562e"), ("seafoam", "#00cc6a"), ("green", "#107c10"), ("teal", "#038387"),
        ("cyan", "#0099bc"), ("blue", "#0078d4"), ("navy", "#0027b4"), ("purple", "#5c2e91"), ("lilac", "#b146c2"), ("magenta", "#bf0077"), ("platinum", "#69797e")
    ];
}
