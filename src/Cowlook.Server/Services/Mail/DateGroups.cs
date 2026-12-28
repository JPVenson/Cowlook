using System.Globalization;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <summary>Divides a list that is ordered by time into "today", "yesterday" and so on, in the time zone of its reader.</summary>
internal static class DateGroups
{
    public static IReadOnlyList<MessageGroup> Create(
        IReadOnlyList<MessagePlaceDto> rows, bool pinnedFirst, TimeZoneInfo zone, DayOfWeek firstDayOfWeek, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var groups = new List<MessageGroup>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var key = pinnedFirst && row.IsPinned ? "pinned"
                : KeyOf(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.ReceivedAt, zone).DateTime), today, firstDayOfWeek);
            if (groups is [.., var last] && last.Key == key)
            {
                groups[^1] = last with { Count = last.Count + 1 };
            }
            else
            {
                groups.Add(new(key, index, 1));
            }
        }

        return groups;
    }

    public static string KeyOf(DateOnly day, DateOnly today, DayOfWeek firstDayOfWeek)
    {
        var week = today.AddDays(-(((int)today.DayOfWeek - (int)firstDayOfWeek + 7) % 7));
        var month = new DateOnly(today.Year, today.Month, 1);
        return day >= today ? "today"
            : day == today.AddDays(-1) ? "yesterday"
            : day >= week ? "thisWeek"
            : day >= week.AddDays(-7) ? "lastWeek"
            : day >= month ? "thisMonth"
            : day >= month.AddMonths(-1) ? "lastMonth"
            : string.Create(CultureInfo.InvariantCulture, $"month:{day:yyyy-MM}");
    }

    public static TimeZoneInfo FindZone(string? id) => id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
}
