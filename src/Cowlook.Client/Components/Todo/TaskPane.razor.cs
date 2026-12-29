using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Todo;

/// <summary>Everything about one task. There is no button to save: each field is stored when it is left.</summary>
/// <remarks>What somebody has typed stays in the field until it is stored, whatever arrives from elsewhere meanwhile.</remarks>
public sealed partial class TaskPane : IDisposable
{
    private static readonly string[] Levels = ["high", "normal", "low"];
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(3);

    private string? title, notes;

    /// <summary>The task as it was when somebody began to type there.</summary>
    private TaskDetail? titleBasis, notesBasis;
    private string step = "";
    private Pick asking;
    private int typed;
    private bool isDisposed;
    private ElementReference host;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The task as it is on the screen, with changes that are on their way.</summary>
    [Parameter, EditorRequired] public TaskDetail Detail { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }
    [Parameter] public EventCallback<TaskSummary> Deleted { get; set; }

    private enum Pick { Nothing, Day, Time, Rule }

    private TaskSummary Summary => Detail.Summary;
    private bool IsDone => TaskEdit.IsDone(Summary);
    private bool IsRolling => Tasks.Lists.FirstOrDefault(list => list.CalendarId == Summary.CalendarId)?.IsRolling == true;

    private bool IsDoneOccurrence => IsDone && Summary.IsRecurring && Summary.OccurrenceKey is not null;
    private bool CanWrite => Summary.CanEdit && Tasks.IsSelectedLoaded && !IsDoneOccurrence;
    private bool IsInMyDay => Summary.MyDay == Tasks.Today;
    private bool IsOverdue => !IsDone && DueDay < Tasks.Today;
    private DateOnly? DueDay => TaskDates.DayOf(Summary.Due, Tasks.Zone);
    private TaskListSummary? List => Tasks.Lists.FirstOrDefault(list => list.CalendarId == Summary.CalendarId);
    private string CheckLabel => Text.Format(IsDone ? "Todo.Reopen" : "Todo.Complete", Summary.Title);
    private string StarLabel => Text.Format(Summary.Importance == "high" ? "Todo.Unstar" : "Todo.Star", Summary.Title);

    /// <summary>The first of the reminders. Another program can have made several, and cowlook replaces all of them together.</summary>
    private DateTime? Reminder => Detail.Reminders.Select(reminder => TaskReminders.TimeOf(reminder, Summary.Due, Summary.Start, Tasks.Zone)).Where(time => time is not null).Min();

    private IReadOnlyList<MenuItem> ListItems => [.. Tasks.Lists.Where(list => list.CanWrite)
        .Select(list => new MenuItem("tasks.moveTo", Accounts.NameIn(list.AccountId, list.Name), () => Tasks.MoveAsync(Summary, list.CalendarId), Colour: list.Color, IsChecked: list.CalendarId == Summary.CalendarId))];

    private IReadOnlyList<MenuItem> ImportanceItems => [.. Levels
        .Select(level => new MenuItem($"tasks.importance.{level}", Text[$"Todo.Importance.{level}"], () => Tasks.EditAsync(new(Importance: level)), IsChecked: level == Summary.Importance))];

    /// <summary>The pane and not a field, because a field would open the keyboard of a phone.</summary>
    public ValueTask FocusAsync() => host.FocusAsync();

    public void Dispose()
    {
        isDisposed = true;
        if (CanWrite && notes is not null && notes != Detail.Notes)
        {
            // Going to another part of the application does not always take the focus out of the field first.
            _ = Tasks.ChangeAsync(Summary, new(Notes: notes));
        }
    }

    private void NoteTitle(ChangeEventArgs args)
    {
        titleBasis = title is null ? Detail : titleBasis;
        title = args.Value as string ?? "";
    }

    private async Task SaveTitleAsync()
    {
        var text = TaskEdit.CleanTitle(title ?? "");
        if (text.Length == 0 || text == Summary.Title || await Tasks.EditAsync(new(Title: text), titleBasis))
        {
            title = null;
        }
    }

    private Task HandleTitleKeyAsync(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            title = null;
        }

        return args.Key == "Enter" ? SaveTitleAsync() : Task.CompletedTask;
    }

    private async Task NoteNotesAsync(ChangeEventArgs args)
    {
        notesBasis = notes is null ? Detail : notesBasis;
        notes = args.Value as string ?? "";
        var mine = ++typed;
        await Task.Delay(QuietPeriod, Clock);
        if (mine == typed && !isDisposed)
        {
            await SaveNotesAsync();
        }
    }

    private async Task SaveNotesAsync()
    {
        typed++;
        var text = notes;
        if (text is null || text == (Detail.Notes ?? "") || await Tasks.EditAsync(new(Notes: text), notesBasis))
        {
            // Somebody can have gone on typing meanwhile, and that is based on what is stored now.
            (notes, notesBasis) = (notes == text ? null : notes, Tasks.Selected);
        }
    }

    private async Task ResolveAsync(bool keepsMine)
    {
        await Tasks.ResolveConflictAsync(keepsMine);
        (title, notes) = (null, null);
    }

    private async Task AddStepAsync()
    {
        if (TaskEdit.CleanTitle(step) is not { Length: > 0 } text)
        {
            return;
        }

        step = "";
        if (!await Tasks.EditAsync(new(Steps: [.. Detail.Steps, new(text)])) && step.Length == 0)
        {
            step = text;
        }
    }

    private Task RenameStepAsync(int index, TaskStep old, string? text) => SetStepAsync(index, TaskEdit.CleanTitle(text ?? "") is { Length: > 0 } title ? old with { Title = title } : null);

    /// <param name="changed">Null takes the step away.</param>
    private async Task SetStepAsync(int index, TaskStep? changed) => await Tasks.EditAsync(new(Steps:
        [.. Detail.Steps.Index().Where(entry => entry.Index != index || changed is not null).Select(entry => entry.Index == index ? changed! : entry.Item)]));

    private Task Ask(Pick what)
    {
        asking = what;

        // Called from an entry of a menu, which renders only itself.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task SetDueAsync(DateOnly? day)
    {
        asking = Pick.Nothing;
        await Tasks.EditAsync(TaskChanges.SetDue(Detail, day, Tasks.Zone));
    }

    private async Task SetReminderAsync(DateTime? time)
    {
        asking = Pick.Nothing;
        await Tasks.EditAsync(TaskChanges.SetReminder(Detail, time, Tasks.Zone, IsRolling));
    }

    private async Task SetRecurrenceAsync(Recurrence? recurrence)
    {
        asking = Pick.Nothing;
        await Tasks.EditAsync(TaskChanges.SetRecurrence(Detail, recurrence, Tasks.Today, Tasks.Zone, IsRolling));
    }
}
