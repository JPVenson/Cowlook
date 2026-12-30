namespace Cowlook.Client.Services;

/// <summary>The time zones somebody can choose from.</summary>
public static class ZoneChoices
{
    /// <param name="now">The offset is that of this time, because that is how people check that they have found the right one.</param>
    public static IReadOnlyList<(string Id, string Offset)> At(DateTimeOffset now) =>
        [.. TimeZoneInfo.GetSystemTimeZones().Where(zone => zone.HasIanaId && (zone.Id.Contains('/', StringComparison.Ordinal) || zone.Id == "UTC"))
            .Where(zone => !zone.Id.StartsWith("Etc/", StringComparison.Ordinal) && !zone.Id.StartsWith("posix/", StringComparison.Ordinal) && !zone.Id.StartsWith("right/", StringComparison.Ordinal))
            .OrderBy(zone => zone.Id, StringComparer.Ordinal).Select(zone => (zone.Id, Write(zone.GetUtcOffset(now))))];

    private static string Write(TimeSpan offset) => offset < TimeSpan.Zero ? $"−{offset:hh\\:mm}" : $"+{offset:hh\\:mm}";
}
