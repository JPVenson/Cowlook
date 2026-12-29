using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Todo;

/// <summary>One task in the list.</summary>
/// <remarks>The list is one stop for the Tab key: only the row with the focus lets its buttons be reached that way.</remarks>
public sealed partial class TaskLine
{
    private ElementReference opener;
    private MouseEventArgs? menuAt;
    private object? shown;
    private bool isStale = true;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public TaskSummary Task { get; set; } = default!;

    /// <summary>Its details are open.</summary>
    [Parameter] public bool IsActive { get; set; }
    [Parameter] public bool IsTabStop { get; set; }

    /// <summary>Another text as soon as a list has another name, colour or right. The row and its menu name lists.</summary>
    [Parameter] public string ListsVersion { get; set; } = "";

    /// <summary>In a view over all lists. In a list everybody knows where they are.</summary>
    [Parameter] public bool ShowsList { get; set; }
    [Parameter] public bool ShowsMyDay { get; set; }
    [Parameter] public bool CanMoveUp { get; set; }
    [Parameter] public bool CanMoveDown { get; set; }
    [Parameter] public bool IsDropTarget { get; set; }

    /// <summary>The menu opens upwards, because there is no room below.</summary>
    [Parameter] public bool IsNearEnd { get; set; }
    [Parameter] public EventCallback Opened { get; set; }
    [Parameter] public EventCallback Focused { get; set; }
    [Parameter] public EventCallback<bool> Checked { get; set; }
    [Parameter] public EventCallback<TaskChangeRequest> Changed { get; set; }
    [Parameter] public EventCallback<Guid> ListChosen { get; set; }
    [Parameter] public EventCallback Deleted { get; set; }

    /// <summary>By how many rows the task shall move.</summary>
    [Parameter] public EventCallback<int> Moved { get; set; }

    /// <summary>The focus shall go to another row.</summary>
    [Parameter] public EventCallback<int> FocusMoved { get; set; }
    [Parameter] public EventCallback DragStarted { get; set; }
    [Parameter] public EventCallback DragEnded { get; set; }
    [Parameter] public EventCallback DragEntered { get; set; }
    [Parameter] public EventCallback Dropped { get; set; }

    private bool IsDone => TaskEdit.IsDone(Task);
    private bool IsImportant => Task.Importance == "high";
    private bool IsOverdue => !IsDone && TaskDates.DayOf(Task.Due, Tasks.Zone) < Tasks.Today;
    private bool CanWrite => Task.CanEdit;
    private bool CanDrag => CanWrite && !IsDone;
    private int Tab => IsTabStop ? 0 : -1;
    private TaskListSummary? List => Tasks.Lists.FirstOrDefault(list => list.CalendarId == Task.CalendarId);
    private string CheckLabel => Text.Format(IsDone ? "Todo.Reopen" : "Todo.Complete", Task.Title);
    private string StarLabel => Text.Format(IsImportant ? "Todo.Unstar" : "Todo.Star", Task.Title);

    private IReadOnlyList<MenuItem> MenuItems
    {
        get
        {
            List<MenuItem> items = [];
            if (!IsDone)
            {
                var isInMyDay = Task.MyDay == Tasks.Today;
                items.Add(new("tasks.myDay", Text[isInMyDay ? "Todo.RemoveFromMyDay" : "Todo.AddToMyDay"], () => Changed.InvokeAsync(TaskChanges.SetMyDay(!isInMyDay, Tasks.Today)), "sun"));
                items.Add(new("tasks.star", Text[IsImportant ? "Todo.UnmarkImportant" : "Todo.MarkImportant"], () => Changed.InvokeAsync(new(Importance: IsImportant ? "normal" : "high")), "star"));
                if (!Task.IsRecurring)
                {
                    items.Add(new("tasks.due.today", Text["Todo.DueToday"], () => SetDue(Tasks.Today), "calendar", StartsGroup: true));
                    items.Add(new("tasks.due.tomorrow", Text["Todo.DueTomorrow"], () => SetDue(Tasks.Today.AddDays(1)), "calendar"));
                }

                items.Add(new("tasks.moveUp", Text["Todo.MoveUp"], () => Moved.InvokeAsync(-1), "up", IsDisabled: !CanMoveUp, StartsGroup: true));
                items.Add(new("tasks.moveDown", Text["Todo.MoveDown"], () => Moved.InvokeAsync(1), "low", IsDisabled: !CanMoveDown));
            }

            items.AddRange(Tasks.Lists.Where(list => list.CanWrite && list.CalendarId != Task.CalendarId).Select((list, index) =>
                new MenuItem("tasks.moveTo", Text.Format("Todo.MoveTo", Accounts.NameIn(list.AccountId, list.Name)), () => ListChosen.InvokeAsync(list.CalendarId), Colour: list.Color, StartsGroup: index == 0)));
            items.Add(new("tasks.delete", Text["Todo.Delete"], () => Deleted.InvokeAsync(), "trash", StartsGroup: true));
            return items;
        }
    }

    public ValueTask FocusAsync() => opener.FocusAsync();

    /// <remarks>
    /// The list renders for every key and every click, and drawing hundreds of rows takes a second. So a row is drawn only when
    /// it looks different. The callbacks are new each time and do not count. That is why the markup calls them through methods,
    /// which find the present ones.
    /// </remarks>
    protected override void OnParametersSet()
    {
        // A record compares its lists by reference, and every answer has new ones. The row shows neither categories nor version.
        var now = (Task with { Categories = [], Etag = "" }, IsActive, IsTabStop, (ShowsList, ShowsMyDay, CanMoveUp, CanMoveDown, IsDropTarget, IsNearEnd), ListsVersion, Tasks.Today, Text);
        isStale |= !now.Equals(shown);
        shown = now;
    }

    protected override bool ShouldRender()
    {
        var renders = isStale;
        isStale = false;
        return renders;
    }

    private void OpenMenu(MouseEventArgs args) => (menuAt, isStale) = (CanWrite ? args : null, true);

    private async Task CloseMenuAsync()
    {
        (menuAt, isStale) = (null, true);
        await opener.FocusAsync();
    }

    private Task SetDue(DateOnly day) => Changed.InvokeAsync(new(Due: TaskDates.ToDue(day, Task.Due, Task.Start, Tasks.Zone)));

    private Task HandleKeyAsync(KeyboardEventArgs args) => args switch
    {
        { Key: "ArrowUp" or "ArrowDown", AltKey: true } => (args.Key == "ArrowUp" ? CanMoveUp : CanMoveDown) ? Moved.InvokeAsync(args.Key == "ArrowUp" ? -1 : 1) : System.Threading.Tasks.Task.CompletedTask,
        { Key: "ArrowUp" } => FocusMoved.InvokeAsync(-1),
        { Key: "ArrowDown" } => FocusMoved.InvokeAsync(1),
        { Key: "Delete" } when CanWrite => Deleted.InvokeAsync(),
        _ => System.Threading.Tasks.Task.CompletedTask
    };
}
