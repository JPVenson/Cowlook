using Cowlook.Client.Core.Services;

namespace Cowlook.Client.Services;

/// <summary>The time zone every date and time is shown in.</summary>
internal static class DisplayZone
{
    private const string Variable = "TZ";
    private static readonly string Browser = TimeZoneInfo.Local.Id;

    /// <summary>
    /// Makes the wish of the person the local zone of this program, so that nothing else has to know about it. It has to happen before
    /// the first time is worked out.
    /// </summary>
    public static void Use(ISettingsService settings)
    {
        var id = settings.TimeZone == "auto" ? Browser : settings.TimeZone;
        if (id != TimeZoneInfo.Local.Id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
        {
            Environment.SetEnvironmentVariable(Variable, id);
            TimeZoneInfo.ClearCachedData();
        }
    }
}
