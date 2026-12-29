using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Todo;

/// <summary>The line in which a new task is typed. It is empty again at once, so that the next one can follow.</summary>
public sealed partial class TaskInput
{
    private string title = "";
    private Guid? listId;
    private DateOnly? due;
    private DateTime? remindAt;
    private Recurrence? recurrence;
    private Pick asking;
    private bool focusesInput;
    private ElementReference input;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>With the title, once the task is stored.</summary>
    [Parameter] public EventCallback<string> Added { get; set; }

    private enum Pick { Nothing, Day, Time, Rule }

    private TaskListSummary? Target => Tasks.Lists.FirstOrDefault(list => list.CalendarId == listId) ?? Tasks.TargetList;

    private IReadOnlyList<MenuItem> ListItems =>
        [.. Tasks.Lists.Where(list => list.CanWrite).Select(list => new MenuItem("tasks.add.list.choose", Accounts.NameIn(list.AccountId, list.Name), () => ChooseList(list.CalendarId), Colour: list.Color, IsChecked: list.CalendarId == Target?.CalendarId))];

    public ValueTask FocusAsync() => input.FocusAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesInput)
        {
            focusesInput = false;
            await input.FocusAsync();
        }
    }

    private static string ClassFor(bool isChosen) => isChosen ? "cl-icon-button cl-chosen" : "cl-icon-button";

    private async Task AddAsync()
    {
        if (TaskEdit.CleanTitle(title) is not { Length: > 0 } text)
        {
            return;
        }

        var typed = new NewTask(text, listId, due, remindAt, recurrence);
        Reset();
        if (await Tasks.AddAsync(typed))
        {
            await Added.InvokeAsync(text);
        }
        else if (title.Length == 0)
        {
            // Nothing that was typed is lost, unless somebody already types the next one.
            (title, listId, due, remindAt, recurrence) = (typed.Title, typed.ListId, typed.Due, typed.RemindAt, typed.Recurrence);
        }
    }

    private void Reset() => (title, listId, due, remindAt, recurrence) = ("", null, null, null, null);

    private void HandleKey(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            Reset();
        }
    }

    private Task Ask(Pick what)
    {
        (asking, focusesInput) = (what, what == Pick.Nothing);

        // Called from an entry of a menu, which renders only itself.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task ChooseList(Guid id)
    {
        listId = id;
        return Ask(Pick.Nothing);
    }

    private Task SetDue(DateOnly? day)
    {
        due = day;
        if (recurrence?.Pattern is { } pattern)
        {
            recurrence = day is { } chosen ? recurrence with { Pattern = TaskRepetition.MoveTo(pattern, chosen) } : null;
        }

        return Ask(Pick.Nothing);
    }

    private Task SetReminder(DateTime? time)
    {
        remindAt = time;
        return Ask(Pick.Nothing);
    }

    private Task SetRecurrence(Recurrence? chosen)
    {
        recurrence = chosen;
        if (chosen?.Pattern is { } pattern)
        {
            // Whatever repeats needs a first day, and it should be visible which one that is.
            due = TaskRepetition.FirstDay(pattern, due ?? Tasks.Today);
        }

        return Ask(Pick.Nothing);
    }
}
