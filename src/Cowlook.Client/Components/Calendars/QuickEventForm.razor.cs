using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The short way to a new event: a title beside the time somebody has chosen (specs/ui-05, section 7.3).</summary>
public sealed partial class QuickEventForm
{
    private ElementReference title;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventEdit Edit { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Somebody clicked elsewhere although there is a title.</summary>
    [Parameter] public EventCallback Abandoned { get; set; }
    [Parameter] public EventCallback Saved { get; set; }
    [Parameter] public EventCallback MoreRequested { get; set; }

    /// <summary>The times were changed here, so the surface has to follow.</summary>
    [Parameter] public EventCallback TimesChanged { get; set; }

    private IReadOnlyList<CalendarSummary> Writable => [.. Service.Calendars.Where(calendar => calendar.CanWrite)];
    private DateTime Start => Edit.StartDate.ToDateTime(Edit.StartTime);
    private DateTime End => Edit.EndDate.ToDateTime(Edit.EndTime);

    /// <summary>For the time after a question, which has taken the focus away.</summary>
    public ValueTask FocusAsync() => title.FocusAsync();

    private Task TakeTimes((DateTime Start, DateTime End) times)
    {
        Edit.MoveStart(DateOnly.FromDateTime(times.Start), TimeOnly.FromDateTime(times.Start), DayOfWeek.Monday);
        (Edit.EndDate, Edit.EndTime) = (DateOnly.FromDateTime(times.End), TimeOnly.FromDateTime(times.End));
        return TimesChanged.InvokeAsync();
    }

    private Task LeaveAsync() => Edit.Title.Trim().Length == 0 ? Closed.InvokeAsync() : Abandoned.InvokeAsync();

    private Task SaveOnEnterAsync(KeyboardEventArgs args) =>
        args is { Key: "Enter", CtrlKey: false, MetaKey: false } && Edit.IsValid && Edit.Title.Trim().Length > 0 ? Saved.InvokeAsync() : Task.CompletedTask;

    private Task HandleKeyAsync(KeyboardEventArgs args) =>
        (args.CtrlKey || args.MetaKey) && args.Key is ("Enter" or "s") && Edit.IsValid ? Saved.InvokeAsync() : Task.CompletedTask;
}
