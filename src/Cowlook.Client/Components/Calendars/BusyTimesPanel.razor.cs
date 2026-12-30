using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Shows when the people of a meeting are busy on its day, and proposes the next time at which everybody is free (specs/ui-05, section 8.9).</summary>
public sealed partial class BusyTimesPanel
{
    private const int MaxPeople = 50;

    /// <summary>What is asked for at once, so that another day needs no request and there is something to propose.</summary>
    private const int DaysBefore = 7, DaysAfter = 21, DaysToPropose = 7;

    private BusyPlan? plan;
    private (Guid Account, string People, string Zone) known;
    private DateOnly from, to;
    private bool isLoading, hasFailed;
    private int question;

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private ISharingService Sharing { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventEdit Edit { get; set; } = default!;
    [Parameter] public EventCallback<(DateTime Start, DateTime End)> TimeChosen { get; set; }

    private DateTime Start => Edit.IsAllDay ? Edit.StartDate.ToDateTime(TimeOnly.MinValue) : Edit.StartDate.ToDateTime(Edit.StartTime);
    private DateTime End => Edit.IsAllDay ? Edit.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue) : Edit.EndDate.ToDateTime(Edit.EndTime);

    /// <summary>A room is somebody who has to be free as well.</summary>
    private IReadOnlyList<MailAddress> Others => [.. Edit.Required.Concat(Edit.Optional).Concat(Edit.Rooms.Select(room => new MailAddress(room.Name, room.Address))).DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase)
        .Where(person => !IsMe(person.Address)).Take(MaxPeople - 1)];

    private IEnumerable<MailAddress> Everybody => Others.Prepend(new(null, Session.MailboxAddress));

    /// <summary>Null if the server of this calendar tells nobody when somebody is busy.</summary>
    private Guid? AccountId => Calendar.FindCalendar(Edit.CalendarId) is { } calendar
        && Calendar.Accounts.Any(account => account.AccountId == calendar.AccountId && account.CanOpenShared) ? calendar.AccountId : null;

    /// <summary>The working day, and the event if it goes beyond.</summary>
    private (DateTime Start, DateTime End) Day
    {
        get
        {
            var midnight = Edit.StartDate.ToDateTime(TimeOnly.MinValue);
            if (Edit.IsAllDay || Edit.EndDate != Edit.StartDate)
            {
                return (midnight, midnight.AddDays(1));
            }

            var work = Settings.Calendar.HoursOn(Edit.StartDate.DayOfWeek);
            var (first, last) = (Math.Min(work.Start.Hour, Edit.StartTime.Hour), Math.Max(LastHour(work.End), LastHour(Edit.EndTime)));
            return (midnight.AddHours(first), midnight.AddHours(Math.Max(last, first + 1)));

            static int LastHour(TimeOnly time) => time.Minute == 0 ? time.Hour : time.Hour + 1;
        }
    }

    private IEnumerable<DateTime> Hours
    {
        get
        {
            var (start, end) = Day;
            var step = (end - start).TotalHours > 14 ? 3 : (end - start).TotalHours > 6 ? 2 : 1;
            for (var hour = start; hour < end; hour = hour.AddHours(step))
            {
                yield return hour;
            }
        }
    }

    private IReadOnlyList<MailAddress> Busy => [.. Everybody.Where(person => plan?.IsBusy(person.Address, Start, End) == true)];

    private DateTime? Proposal => plan is null || Edit.IsAllDay || !Edit.IsEndValid || Busy.Count == 0 ? null
        : plan.FindFree(Start > Calendar.Now ? Start : Calendar.Now, End - Start, Settings.Calendar);

    private string Summary => hasFailed ? Text["Calendar.Busy.failed"]
        : plan is null ? Text["Calendar.Busy.loading"]
        : Busy is { Count: > 0 } busy ? Text.Say(busy.Count == 1 && IsMe(busy[0].Address) ? "Busy.onlyYou" : "Busy.some",
            string.Join(", ", busy.Select(person => IsMe(person.Address) ? Text["Calendar.Busy.you"] : person.Name ?? person.Address)))
        : Everybody.Any(person => plan.PeriodsOf(person.Address) is null) ? Text["Calendar.Busy.nobodyKnown"]
        : Text["Calendar.Busy.nobody"];

    protected override async Task OnParametersSetAsync()
    {
        if (AccountId is not { } account || Others.Count == 0)
        {
            return;
        }

        var now = (account, string.Join('\n', Everybody.Select(person => person.Address)), Edit.Zone);
        if (now == known && Edit.StartDate >= from && Edit.StartDate.AddDays(DaysToPropose) <= to)
        {
            return;
        }

        (known, from, to) = (now, Edit.StartDate.AddDays(-DaysBefore), Edit.StartDate.AddDays(DaysAfter));
        (isLoading, hasFailed) = (true, false);
        var turn = ++question;
        var answer = await Sharing.FindBusyAsync(new(account, [.. Everybody.Select(person => person.Address)], from, to, Edit.Zone));
        if (turn == question)
        {
            isLoading = false;
            hasFailed = answer.Value is null;
            plan = answer.Value is { } times ? new(times.People, to, Stored) : null;
        }
    }

    /// <summary>The times are written in the zone of the form, and so is the event as long as nobody has changed its zone.</summary>
    private (DateTime Start, DateTime End)? Stored => Edit.StoredTimes is { } stored && stored.Zone == Edit.Zone ? (stored.Start, stored.End) : null;

    private bool IsMe(string address) => string.Equals(address, Session.MailboxAddress, StringComparison.OrdinalIgnoreCase);

    private string StateOf(string address) => plan?.PeriodsOf(address) is null ? "unknown" : plan.IsBusy(address, Start, End) ? "busy" : "free";

    private IEnumerable<(DateTime Start, DateTime End)> Shown(IReadOnlyList<(DateTime Start, DateTime End)>? periods) => (periods ?? []).Where(period => period.Start < Day.End && period.End > Day.Start);

    private string Describe(IReadOnlyList<(DateTime Start, DateTime End)>? periods) => plan is null ? ""
        : periods is null ? Text["Calendar.Busy.unknown"]
        : Shown(periods).ToList() is { Count: > 0 } shown ? Text.Say("Busy.at", string.Join(", ", shown.Select(period => Text.Hours(Later(period.Start, Day.Start), Earlier(period.End, Day.End)))))
        : Text["Calendar.Busy.free"];

    private string Place(DateTime start, DateTime end)
    {
        var (first, last) = Day;
        var (left, right) = (Later(start, first) - first, Earlier(end, last) - first);
        return string.Create(CultureInfo.InvariantCulture, $"inset-inline-start:{100 * left / (last - first):0.##}%;inline-size:{100 * Math.Max(0, (right - left) / (last - first)):0.##}%");
    }

    private static DateTime Later(DateTime one, DateTime other) => one > other ? one : other;

    private static DateTime Earlier(DateTime one, DateTime other) => one < other ? one : other;
}
