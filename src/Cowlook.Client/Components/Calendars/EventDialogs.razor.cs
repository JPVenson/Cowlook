using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Everything that has to be asked before an event is changed, and what is said when it does not work: which occurrences, who
/// hears of it, what becomes of exceptions (specs/ui-05, sections 7.8 and 9).
/// </summary>
public sealed partial class EventDialogs : IDisposable
{
    private const string This = "this";
    private const string Following = "following";
    private const string All = "all";

    /// <summary>The answer that somebody else goes instead.</summary>
    public const string Delegated = "delegated";

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private Question? Current { get; set; }
    private List<EventNotice> Notices { get; } = [];

    /// <summary>The button Back of the browser takes the page away while something is asked.</summary>
    public void Dispose()
    {
        Current?.Answer.TrySetResult(null);
        Shell.Cover(this, false);
    }

    /// <summary>The scopes somebody can choose from, as entries of a menu or a dialog.</summary>
    public static IReadOnlyList<string> ScopesOf(EventSummary summary) =>
        summary is { HasAttendees: true, IsOrganizer: false } ? [This, All] : [This, Following, All];

    public async Task<string?> AskAsync(string title, string? message, IReadOnlyList<DialogChoice> choices, string confirmLabel, string? cancelLabel = null)
    {
        var question = new Question(title, message, choices, confirmLabel, cancelLabel);
        Show(question);
        return await question.Answer.Task;
    }

    public async Task<bool> ConfirmAsync(string title, string? message, string confirmLabel, string? cancelLabel = null) =>
        await AskAsync(title, message, [new("yes", "")], confirmLabel, cancelLabel) is not null;

    /// <returns>The scope, or null if somebody changed their mind.</returns>
    public Task<string?> AskScopeAsync(EventSummary summary, bool changesDay = false) => AskAsync(
        Text["Calendar.Scope.title"], Text.TitleOf(summary),
        [.. ScopesOf(summary).Select(scope => new DialogChoice(scope, Text[$"Calendar.Scope.{scope}"], changesDay && scope == All, changesDay && scope == All ? Text["Calendar.Scope.otherDay"] : null))],
        Text["Calendar.Ok"]);

    /// <summary>Asks for a new time in fields, as a way to move an event without dragging.</summary>
    public async Task ChangeTimeAsync(CalendarItem item)
    {
        var question = new Question(Text["Calendar.ChangeTime"], null, [], "", null, item);
        Show(question);
        await question.Answer.Task;
        if (question.Result is { IsNone: false } move)
        {
            await MoveAsync(move);
        }
    }

    /// <summary>Asks for the time somebody suggests to the organiser.</summary>
    /// <returns>Null if they changed their mind.</returns>
    public async Task<EventMove?> AskProposalAsync(CalendarItem item)
    {
        var question = new Question(Text["Calendar.Propose.title"], null, [], "", null, item, IsProposal: true);
        Show(question);
        await question.Answer.Task;
        return question.Result is { IsNone: false } move ? move : null;
    }

    /// <returns>Whether the event is where it was put.</returns>
    public async Task<bool> MoveAsync(EventMove move)
    {
        var summary = move.Item.Event;
        var scope = All;
        if (summary.IsRecurring)
        {
            if (await AskScopeAsync(summary, move.ChangesDay) is not { } chosen)
            {
                return false;
            }

            scope = chosen;
        }

        if (summary is { HasAttendees: true, IsOrganizer: true } && SchedulingOf(summary)?.OrganizerMail == "server" && (move.End > Calendar.Now || move.Item.End > Calendar.Now)
            && !await ConfirmAsync(Text["Calendar.SendUpdate.title"], Text["Calendar.SendUpdate.text"], Text["Calendar.SendUpdate"]))
        {
            return false;
        }

        return (await ApplyAsync((exceptions, overwrites) => Calendar.MoveAsync(move, scope, exceptions, overwrites), !move.ChangesDay)).IsDone;
    }

    /// <summary>Puts an event into another calendar, and to another time as well if it was dropped there. A series goes as a whole and keeps its times.</summary>
    /// <returns>Whether the event is where it was put.</returns>
    public async Task<bool> MoveToAsync(EventMove move, Guid calendarId)
    {
        var summary = move.Item.Event;
        var refusal = Calendar.FindCalendar(calendarId) is not { CanWrite: true } target ? "Calendar.ReadOnlyTarget"
            : summary.HasAttendees && target.AccountId != summary.AccountId ? "Calendar.MeetingStays" : null;
        if (refusal is not null)
        {
            Tell(new(Text[refusal]));
            return false;
        }

        if (summary.IsRecurring ? !await ConfirmAsync(Text["Calendar.MoveSeries.title"], Text["Calendar.MoveSeries.text"], Text["Calendar.MoveSeries"]) : !move.HasSameTime && !await MoveAsync(move with { CalendarId = null }))
        {
            return false;
        }

        return (await ApplyAsync((_, _) => Calendar.MoveToAsync(summary, calendarId))).IsDone;
    }

    /// <summary>Changes one thing without the form. The attendees hear only of what concerns them, which is the title.</summary>
    public async Task<bool> ChangeAsync(CalendarItem item, EventPatch patch)
    {
        var summary = item.Event;
        if ((summary.IsRecurring ? await AskScopeAsync(summary) : All) is not { } scope)
        {
            return false;
        }

        if (patch.Title is not null && summary is { HasAttendees: true, IsOrganizer: true } && SchedulingOf(summary)?.OrganizerMail == "server" && item.End > Calendar.Now
            && !await ConfirmAsync(Text["Calendar.SendUpdate.title"], Text["Calendar.SendUpdate.text"], Text["Calendar.SendUpdate"]))
        {
            return false;
        }

        return (await ApplyAsync((_, overwrites) => Calendar.ChangeAsync(summary, patch, scope, overwrites))).IsDone;
    }

    public async Task<bool> DeleteAsync(EventSummary summary, string? scope = null)
    {
        var isInvited = summary is { HasAttendees: true, IsOrganizer: false };
        if (scope is null && summary.IsRecurring)
        {
            scope = await AskScopeAsync(summary);
            if (scope is null)
            {
                return false;
            }
        }

        var (title, message, label, keep) = summary switch
        {
            { HasAttendees: true, IsOrganizer: true } => ("CancelMeeting.title", SchedulingOf(summary)?.OrganizerMail == "server" ? "CancelMeeting.text" : null, "CancelMeeting", "KeepMeeting"),
            _ when isInvited => ("Remove.title", summary.MyResponse != "declined" && SchedulingOf(summary)?.Replies == "server" ? "Remove.text" : null, "Remove", null),
            _ => ("Delete.title", null, "Delete", (string?)null)
        };
        if (!await ConfirmAsync(Text[$"Calendar.{title}"], message is null ? Text.TitleOf(summary) : Text[$"Calendar.{message}"], Text[$"Calendar.{label}"], keep is null ? null : Text[$"Calendar.{keep}"]))
        {
            return false;
        }

        return (await ApplyAsync((_, _) => Calendar.DeleteAsync(summary, scope ?? All))).IsDone;
    }

    public async Task RespondAsync(EventSummary summary, string response)
    {
        var scope = All;
        if (summary.IsRecurring && summary.OccurrenceKey is not null)
        {
            if (await AskAsync(Text["Calendar.Scope.title"], Text.TitleOf(summary), [new(This, Text["Calendar.Scope.this"]), new(All, Text["Calendar.Scope.all"])], Text[$"Calendar.Answer.{response}"]) is not { } chosen)
            {
                return;
            }

            scope = chosen;
        }

        MailAddress? person = null;
        if (response == Delegated)
        {
            var question = new Question("", null, [], "", null, Delegating: summary);
            Show(question);
            await question.Answer.Task;
            if ((person = question.Person) is null)
            {
                return;
            }
        }

        await ApplyAsync((_, _) => Calendar.RespondAsync(summary, response, scope == All, person));
    }

    /// <summary>Somebody else can go only where the calendar server tells the organiser and that person. Of the servers here SOGo does.</summary>
    public static bool CanDelegate(EventSummary summary, ICalendarService calendar, IAccountService accounts) =>
        summary is { CanRespond: true, Organizer: not null } && summary.AccountId == accounts.Own?.Id && calendar.FindCalendar(summary.CalendarId)?.Scheduling.Replies == "server";

    private void AnswerPerson(MailAddress? person)
    {
        Current!.Person = person;
        Answer(person is null ? null : "yes");
    }

    /// <summary>
    /// Carries out a change. If changed occurrences are in the way it asks what to do with them, and a failure is told where the
    /// caller does not do it.
    /// </summary>
    /// <param name="canShift">Only the time of day has changed, so exceptions can follow.</param>
    /// <param name="tells">False for a form, which shows the failure itself.</param>
    public async Task<EventResult> ApplyAsync(Func<string, bool, Task<EventResult>> change, bool canShift = false, bool tells = true, bool overwrites = false)
    {
        var result = await change("fail", overwrites);
        if (result.Code == ProblemCodes.ExceptionsAffected)
        {
            var choice = await AskAsync(Text["Calendar.Exceptions.title"], Text.Say(result.Count == 1 ? "Exceptions.text.1" : "Exceptions.text", result.Count),
                [new("shift", Text["Calendar.Exceptions.shift"], !canShift, canShift ? null : Text["Calendar.Exceptions.noShift"]), new("drop", Text["Calendar.Exceptions.drop"])],
                Text["Calendar.Ok"]);
            if (choice is null)
            {
                return result;
            }

            result = await change(choice, overwrites);
        }

        if (!result.IsDone && tells)
        {
            var (label, again) = result.Code switch
            {
                ProblemCodes.StateMismatch => (Text["Calendar.ApplyAgain"], true),
                EventResult.NoAnswer or ProblemCodes.ProviderUnreachable => (Text["Retry"], false),
                _ => (null, false)
            };
            Tell(new(Text.Problem(result), label, label is null ? null : () => ApplyAsync(change, canShift, tells, again)));
        }

        return result;
    }

    public void Tell(EventNotice notice)
    {
        Notices.RemoveAll(other => other.Message == notice.Message);
        Notices.Add(notice);
        StateHasChanged();
    }

    /// <summary>Whether the calendar server writes to other people. Nothing here may claim it if it does not.</summary>
    private CalendarScheduling? SchedulingOf(EventSummary summary) => Calendar.FindCalendar(summary.CalendarId)?.Scheduling;

    private Task RunAsync(EventNotice notice, Func<Task> run)
    {
        Notices.Remove(notice);
        return run();
    }

    private void Show(Question? question)
    {
        Current?.Answer.TrySetResult(null);
        Current = question;
        Shell.Cover(this, question is not null);
        StateHasChanged();
    }

    private void Answer(string? value)
    {
        var question = Current;
        Current = null;
        Shell.Cover(this, false);
        question?.Answer.TrySetResult(value);
    }

    private void AnswerTime((DateTime Start, DateTime End)? times)
    {
        if (Current is { Move: { } item } question)
        {
            question.Result = times is { } chosen ? new(item, chosen.Start, chosen.End) : null;
        }

        Answer(null);
    }

    private sealed record Question(string Title, string? Message, IReadOnlyList<DialogChoice> Choices, string ConfirmLabel, string? CancelLabel, CalendarItem? Move = null, bool IsProposal = false, EventSummary? Delegating = null)
    {
        public MailAddress? Person { get; set; }
        public TaskCompletionSource<string?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public EventMove? Result { get; set; }
    }
}
