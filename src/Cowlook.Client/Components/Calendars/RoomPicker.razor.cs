using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Books rooms and equipment for an event, and says which of them are free at its time (specs/ui-05, section 8.9a). The server has the last word when the event is saved.</summary>
public sealed partial class RoomPicker
{
    /// <summary>As many as the server tells about at once.</summary>
    private const int Most = 50;

    /// <summary>What is asked for beside the days of the event, so that a few changes of the time need no request.</summary>
    private const int DaysAround = 7;

    private BusyPlan? plan;
    private (DateOnly From, DateOnly To, string Zone)? known;
    private bool isOpen, isLoading;
    private int question;

    [Inject] private IRoomService Rooms { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private ISharingService Sharing { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventEdit Edit { get; set; } = default!;

    /// <summary>Raised after a room was added or taken away.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    private (DateTime Start, DateTime End) Time => Edit.IsAllDay ? (Edit.StartDate.ToDateTime(TimeOnly.MinValue), Edit.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue))
        : (Edit.StartDate.ToDateTime(Edit.StartTime), Edit.EndDate.ToDateTime(Edit.EndTime));

    /// <summary>Those of the own mail server, which books them only for a meeting in one of its calendars.</summary>
    private IReadOnlyList<BookableRoom> Offered => Calendar.FindCalendar(Edit.CalendarId) is { CanInvite: true } calendar && calendar.AccountId == Accounts.Own?.Id ? [.. Rooms.Items.Take(Most)] : [];

    protected override async Task OnInitializedAsync() => await Rooms.LoadAsync();

    protected override async Task OnParametersSetAsync()
    {
        if ((isOpen || Edit.Rooms.Count > 0) && Offered.Count > 0)
        {
            await AskAsync();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (isOpen && known is null)
        {
            await AskAsync();
            StateHasChanged();
        }
    }

    private async Task AskAsync()
    {
        if (known is { } asked && asked.Zone == Edit.Zone && Edit.StartDate >= asked.From && Edit.EndDate <= asked.To)
        {
            return;
        }

        var (from, to) = (Edit.StartDate.AddDays(-DaysAround), Edit.EndDate.AddDays(DaysAround));
        (known, isLoading) = ((from, to, Edit.Zone), true);
        var turn = ++question;
        var answer = await Sharing.FindBusyAsync(new(Accounts.Own!.Id, [.. Offered.Select(room => room.Address)], from, to, Edit.Zone));
        if (turn == question)
        {
            // The event itself is no reason against the room it is in.
            isLoading = false;
            plan = answer.Value is { } times ? new(times.People, to, Edit.StoredTimes is { } stored && stored.Zone == Edit.Zone ? (stored.Start, stored.End) : null) : null;
        }
    }

    private bool IsBooked(BookableRoom room) => Edit.Rooms.Any(known => known.Address.Equals(room.Address, StringComparison.OrdinalIgnoreCase));

    private string StateOf(BookableRoom room) => plan?.PeriodsOf(room.Address) is null ? "unknown" : plan.IsBusy(room.Address, Time.Start, Time.End) ? "busy" : "free";

    private Task SetAsync(BookableRoom room, bool isWanted)
    {
        Edit.SetRoom(room, isWanted);
        return Changed.InvokeAsync();
    }
}
