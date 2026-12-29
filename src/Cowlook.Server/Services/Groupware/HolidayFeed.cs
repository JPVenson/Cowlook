using System.Globalization;
using System.Text;
using Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Writes the holidays of a region as a calendar file, for the same path a calendar from the web takes.</summary>
internal sealed class HolidayFeed(string region, string language, TimeProvider clock)
{
    private const int YearsBack = 1, YearsAhead = 3;

    /// <summary>Counts up when a rule changes, so that stored calendars follow.</summary>
    private const int Edition = 1;

    public Task<(byte[] Content, string? Version)?> FetchAsync(string? knownVersion, CancellationToken cancellationToken)
    {
        var year = clock.GetUtcNow().Year;
        var version = $"{region}.{language}.{year}.{Edition}";
        if (version == knownVersion)
        {
            return Task.FromResult<(byte[], string?)?>(null);
        }

        var file = new GeneratedCalendar();
        foreach (var (holiday, index) in Enumerable.Range(year - YearsBack, YearsBack + YearsAhead + 1).SelectMany(each => HolidayCalendar.List(region, each).Select((holiday, index) => (holiday, index))))
        {
            var day = holiday.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            file.Add($"{region}-{holiday.Date.Year}-{index}@holidays.cowlook", day, language == "de" ? holiday.German : holiday.English);
        }

        return Task.FromResult<(byte[], string?)?>((Encoding.UTF8.GetBytes(file.ToString()), version));
    }
}
