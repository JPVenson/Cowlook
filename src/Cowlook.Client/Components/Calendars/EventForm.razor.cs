using System.Globalization;
using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Everything about an event that can be changed (specs/ui-05, section 8). It keeps what was typed until the server has taken it.</summary>
public sealed partial class EventForm : IAsyncDisposable
{
    private static readonly string[] SimpleShowAs = ["free", "busy"];

    private static IReadOnlyList<string>? zoneNames;
    private bool showsOptional, showsZone;
    private RecipientField? required, optional;
    private ScriptModule? module;
    private ElementReference host, title;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventEdit Edit { get; set; } = default!;

    /// <summary>What is stored, for an existing event.</summary>
    [Parameter] public EventDetail? Detail { get; set; }

    /// <summary>Stores the event. The flag says that it may replace what somebody else has changed.</summary>
    [Parameter, EditorRequired] public Func<bool, Task<EventResult>> Save { get; set; } = default!;

    /// <summary>Why the event could not be saved before the form was opened.</summary>
    [Parameter] public EventResult? Failed { get; set; }
    [Parameter] public EventCallback Closed { get; set; }
    [Parameter] public EventCallback Deleted { get; set; }
    [Parameter] public EventCallback SeriesRequested { get; set; }

    /// <summary>Somebody gives up their changes for what is stored now.</summary>
    [Parameter] public EventCallback Reloaded { get; set; }

    private bool IsSaving { get; set; }
    private EventResult? Failure { get; set; }
    private DateTime Start => Edit.StartDate.ToDateTime(Edit.StartTime);
    private DateTime End => Edit.EndDate.ToDateTime(Edit.EndTime);
    private DayOfWeek FirstDay => Settings.Calendar.FirstDay(Text.Culture);
    private string Heading => Text[Edit.IsNew ? "Calendar.NewEvent" : "Calendar.EditEvent"];
    private bool CanSave => Edit.IsValid && !LeavesWithPeople && !IsSaving && (Edit.IsNew || Edit.HasChanges);

    /// <summary>A calendar of a colleague cannot invite, and neither can one occurrence get other people than its series.</summary>
    private bool CanInvite => Calendar.FindCalendar(Edit.CalendarId)?.CanInvite == true;

    private bool CanRemindByMail => Calendar.FindCalendar(Edit.CalendarId)?.CanRemindByMail == true;

    private IEnumerable<int> MailReminders => (Edit.IsAllDay ? CalendarText.DayReminders : CalendarText.TimedReminders).Union(Edit.MailReminder is { } minutes ? [minutes] : []);

    private string SaveLabel => !Edit.HasAttendees ? "Calendar.Save" : Edit.IsNew ? "Calendar.Send" : End < Calendar.Now && Edit.Recurrence is null ? "Calendar.Save" : "Calendar.SendUpdate";

    /// <summary>A meeting stays with the mailbox it was arranged for, because its server would cancel it.</summary>
    private IReadOnlyList<CalendarSummary> Writable =>
        [.. Calendar.Calendars.Where(calendar => (calendar.CanWrite && (!Edit.HasAttendees || (Edit.Original?.AccountId ?? calendar.AccountId) == calendar.AccountId)) || calendar.Id == Edit.CalendarId)];

    private bool LeavesWithPeople => Edit is { HasAttendees: true, Original: { } original } && Calendar.FindCalendar(Edit.CalendarId) is { } chosen && chosen.AccountId != original.AccountId;
    private IEnumerable<string> ShowAsValues => SimpleShowAs.Contains(Edit.ShowAs) ? SimpleShowAs : [.. SimpleShowAs, Edit.ShowAs];
    private IEnumerable<int> Reminders => (Edit.IsAllDay ? CalendarText.DayReminders : CalendarText.TimedReminders).Union(Edit.Reminder is { } minutes ? [minutes] : []);
    private IReadOnlyList<string> Zones => zoneNames ??= [.. TimeZoneInfo.GetSystemTimeZones().Select(zone => zone.Id).Append(Calendar.Zone).Append(Edit.Zone).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>For the time after a question, which has taken the focus away.</summary>
    public ValueTask FocusAsync() => title.FocusAsync();

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override void OnInitialized() => (showsOptional, Failure) = (Edit.Optional.Count > 0, Failed);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await title.FocusAsync();
            module = new(Script, "./Components/Calendars/EventForm.razor.js");
            await module.RunAsync("watch", host);
        }
    }

    private void TakeTimes((DateTime Start, DateTime End) times)
    {
        Edit.MoveStart(DateOnly.FromDateTime(times.Start), TimeOnly.FromDateTime(times.Start), FirstDay);
        (Edit.EndDate, Edit.EndTime) = (DateOnly.FromDateTime(times.End), TimeOnly.FromDateTime(times.End));
    }

    private void TakeMailReminder(ChangeEventArgs args) =>
        Edit.MailReminder = int.TryParse(args.Value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) ? minutes : null;

    private void TakeReminder(ChangeEventArgs args) =>
        Edit.SetReminder(int.TryParse(args.Value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) ? minutes : null);

    private Task SaveAsync() => SaveAsync(overwrites: false);

    private async Task SaveAsync(bool overwrites)
    {
        // Somebody can press the button with an address that is typed but not finished.
        await (required?.CommitAsync() ?? Task.CompletedTask);
        await (optional?.CommitAsync() ?? Task.CompletedTask);
        if (!CanSave)
        {
            return;
        }

        if (Edit.IsNew && !CanRemindByMail)
        {
            // It was chosen before the calendar was changed.
            Edit.MailReminder = null;
        }

        (IsSaving, Failure) = (true, null);
        StateHasChanged();
        var result = await Save(overwrites);
        IsSaving = false;
        Failure = result.IsDone || result.Code == ProblemCodes.ExceptionsAffected ? null : result;
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args switch
    {
        { Key: "Escape" } => Closed.InvokeAsync(),
        { Key: "s" or "Enter", CtrlKey: true } or { Key: "s" or "Enter", MetaKey: true } => SaveAsync(),
        _ => Task.CompletedTask
    };
}
