using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Contacts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Writes the birthdays in somebody's address books as a calendar file, for the same path a calendar from the web takes.</summary>
internal sealed class BirthdayFeed(PrincipalScope owner, string language, IServiceScopeFactory scopes, ContactIndexer contacts)
{
    /// <summary>A leap year, for those whose year nobody knows.</summary>
    private const int AnyYear = 2000;

    /// <summary>What the calendar can remind of, for those who switch reminders on for it: on the day at nine.</summary>
    private static readonly string[] Reminder = ["BEGIN:VALARM", "ACTION:DISPLAY", "DESCRIPTION:Birthday", "TRIGGER:PT9H", "END:VALARM"];

    public async Task<(byte[] Content, string? Version)?> FetchAsync(string? knownVersion, CancellationToken cancellationToken)
    {
        var file = new GeneratedCalendar();
        foreach (var (key, name, birthday) in await ListAsync(cancellationToken))
        {
            // Whoever was born on 29 February has a birthday every year.
            var isLeapDay = birthday is { Month: 2, Day: 29 };
            var year = birthday.Year is { } known && (!isLeapDay || DateTime.IsLeapYear(known)) ? known : AnyYear;
            var title = language == "de" ? $"Geburtstag von {name}" : $"{name}’s birthday";
            file.Add($"{key}@birthdays.cowlook", string.Create(CultureInfo.InvariantCulture, $"{year:0000}{birthday.Month:00}{birthday.Day:00}"), birthday.Year is { } born ? $"{title} ({born})" : title,
                [isLeapDay ? "RRULE:FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=-1" : "RRULE:FREQ=YEARLY", .. Reminder]);
        }

        var content = Encoding.UTF8.GetBytes(file.ToString());
        var version = Convert.ToHexStringLower(SHA256.HashData(content))[..32];
        return version == knownVersion ? null : (content, version);
    }

    /// <summary>Somebody can be in several address books. Name and day together tell who it is.</summary>
    private async Task<IReadOnlyList<(string Key, string Name, ContactBirthday Birthday)>> ListAsync(CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(owner);
        var found = new Dictionary<string, (string, string, ContactBirthday)>(StringComparer.Ordinal);
        foreach (var raw in await services.ServiceProvider.GetRequiredService<IContactRepository>().ListBirthdayTextsAsync(owner, cancellationToken))
        {
            if (contacts.Parse(raw) is { Birthday: { } birthday } contact && contact.DisplayName.Trim() is { Length: > 0 } name && IsDay(birthday))
            {
                var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{name.ToUpperInvariant()}.{birthday.Month}.{birthday.Day}")))[..24];
                if (!found.TryGetValue(key, out var known) || known.Item3.Year is null)
                {
                    found[key] = (key, name, birthday);
                }
            }
        }

        return [.. found.Values.OrderBy(entry => entry.Item1, StringComparer.Ordinal)];
    }

    private static bool IsDay(ContactBirthday birthday) => birthday is { Month: >= 1 and <= 12, Day: >= 1 } && birthday.Year is null or (> 0 and < 10_000)
        && birthday.Day <= DateTime.DaysInMonth(AnyYear, birthday.Month);
}
