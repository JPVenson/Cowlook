using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Todo;

/// <summary>The tasks of the open view or list, with a line to add one.</summary>
public sealed partial class TaskBoard : IDisposable
{
    private const int MorningEnds = 12, EveningBegins = 18, NightEnds = 4;

    private static readonly string[] Sorts = ["order", "due", "importance", "title", "created"];

    private readonly Dictionary<(Guid, string?), TaskLine> lines = [];
    private bool showsCompleted;
    private TaskSummary? dragged;
    private (Guid, string?)? dropTarget, tabStop, focusNext;
    private TaskPlace? shownPlace;
    private TaskInput? input;
    private ElementReference title;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    /// <summary>Before the title, for a button that opens the lists on a small screen.</summary>
    [Parameter] public RenderFragment? LeadingContent { get; set; }
    [Parameter] public bool ShowsSuggestions { get; set; }
    [Parameter] public EventCallback SuggestionsToggled { get; set; }
    [Parameter] public EventCallback<TaskSummary> Opened { get; set; }

    /// <summary>Somebody wants to share the open list.</summary>
    [Parameter] public EventCallback<TaskListSummary> Shared { get; set; }

    /// <summary>Grows when somebody has changed who has access to a list.</summary>
    [Parameter] public int SharingVersion { get; set; }
    [Parameter] public EventCallback<TaskSummary> DragStarted { get; set; }

    private bool IsMyDay => Tasks.Place == TaskPlace.MyDay && Tasks.Search.Length == 0;

    private string Greeting
    {
        get
        {
            var hour = Clock.GetLocalNow().Hour;
            var greeting = Text[hour is >= NightEnds and < MorningEnds ? "Todo.Morning" : hour is >= MorningEnds and < EveningBegins ? "Todo.Afternoon" : "Todo.Evening"];

            // Without a name the account is called like its address, and nobody wants to be greeted by that.
            var name = Session.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] && !first.Contains('@', StringComparison.Ordinal) ? first : null;
            return name is null ? greeting : $"{greeting}, {name}";
        }
    }

    private string EmptyText => Tasks.Search.Length > 0 ? "Todo.NoResults" : Tasks.CompletedTotal > 0 ? "Todo.Empty.done" : $"Todo.Empty.{Tasks.Place.View}";

    /// <summary>Planned has headings as long as it is sorted by date. Everything else is one list.</summary>
    private IEnumerable<(string? Group, IReadOnlyList<TaskSummary> Tasks)> Groups => Tasks.Place == TaskPlace.Planned && Tasks is { Search.Length: 0, Sort.By: "due" }
        ? Tasks.Open.GroupBy(task => TaskDates.GroupOf(TaskDates.DayOf(task.Due, Tasks.Zone) ?? Tasks.Today, Tasks.Today)).Select(group => ((string?)group.Key, (IReadOnlyList<TaskSummary>)[.. group]))
        : [(null, Tasks.Open)];

    private IReadOnlyList<MenuItem> SortItems =>
    [
        .. Sorts.Select(by => new MenuItem($"tasks.sort.{by}", Text[$"Todo.Sort.{by}"], () => Tasks.SortAsync(new(by, IsDescending: by == "created")), IsChecked: Tasks.Sort.By == by)),
        new("tasks.sort.reverse", Text["Todo.Sort.reverse"], () => Tasks.SortAsync(Tasks.Sort with { IsDescending = !Tasks.Sort.IsDescending }), "sort", IsDisabled: Tasks.Sort.By == "order", StartsGroup: true)
    ];

    public ValueTask FocusTitleAsync() => title.FocusAsync();

    public ValueTask FocusInputAsync() => input?.FocusAsync() ?? ValueTask.CompletedTask;

    public async Task DeleteAsync(TaskSummary task)
    {
        var isWanted = await Shell.ConfirmAsync(Text["Todo.Delete"], Text.Format(task.IsRecurring ? "Todo.DeleteSeriesQuestion" : "Todo.DeleteQuestion", task.Title), Text["Delete"]);
        focusNext = isWanted ? NeighbourOf(task, 1) ?? NeighbourOf(task, -1) : KeyOf(task);
        StateHasChanged();
        if (isWanted)
        {
            await Tasks.DeleteAsync(task);
        }
    }

    public void Dispose() => Tasks.Changed -= Refresh;

    protected override void OnInitialized() => Tasks.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusNext is { } key)
        {
            focusNext = null;
            if (lines.GetValueOrDefault(key) is { } line && Rows().Any(task => KeyOf(task) == key))
            {
                await line.FocusAsync();
            }
        }
    }

    private static (Guid, string?) KeyOf(TaskSummary task) => (task.TaskId, task.OccurrenceKey);

    private void Refresh() => _ = InvokeAsync(() =>
    {
        if (shownPlace != Tasks.Place)
        {
            (shownPlace, showsCompleted, tabStop) = (Tasks.Place, false, null);
            lines.Clear();
        }

        StateHasChanged();
    });

    /// <summary>The row that the Tab key reaches: the last one that had the focus, otherwise the first.</summary>
    private (Guid, string?)? TabStop => tabStop is { } wanted && Rows().Any(task => KeyOf(task) == wanted) ? wanted : Rows().Select(task => ((Guid, string?)?)KeyOf(task)).FirstOrDefault();

    private IEnumerable<TaskSummary> Rows() => showsCompleted ? Groups.SelectMany(group => group.Tasks).Concat(Tasks.Completed) : Groups.SelectMany(group => group.Tasks);

    private bool IsActive(TaskSummary task) => Tasks.Selected?.Summary is { } open && KeyOf(open) == KeyOf(task);

    private void Enter(TaskSummary task) => dropTarget = dragged is not null && Tasks.CanArrange && !TaskEdit.IsDone(task) ? KeyOf(task) : null;

    private (Guid, string?)? NeighbourOf(TaskSummary task, int distance)
    {
        var rows = Rows().ToList();
        var index = rows.FindIndex(row => KeyOf(row) == KeyOf(task)) + distance;
        return index >= 0 && index < rows.Count ? KeyOf(rows[index]) : null;
    }

    private async Task CheckAsync(TaskSummary task, bool isDone)
    {
        // The row leaves its place, so the focus goes on to the next one.
        focusNext = NeighbourOf(task, 1) ?? NeighbourOf(task, -1);
        if (isDone)
        {
            Shell.Report(Text.Format("Todo.WasCompleted", task.Title));
        }

        await Tasks.SetCompletedAsync(task, isDone);
    }

    private void NoteAdded(string name) => Shell.Report(Text.Format("Todo.WasAdded", name));

    private Task ArrangeAsync(TaskSummary task, int index)
    {
        focusNext = KeyOf(task);
        Shell.Report(Text.Format("Todo.Moved", task.Title, index + 1, Tasks.Open.Count));
        return Tasks.ArrangeAsync(task, index);
    }

    private Task StartDragAsync(TaskSummary task)
    {
        dragged = task;
        return DragStarted.InvokeAsync(task);
    }

    private Task EndDragAsync()
    {
        (dragged, dropTarget) = (null, null);
        return DragStarted.InvokeAsync(null);
    }

    private Task DropAsync(TaskSummary target, int index)
    {
        var task = dragged;
        (dragged, dropTarget) = (null, null);
        return task is null || !Tasks.CanArrange || index < 0 || KeyOf(task) == KeyOf(target) ? Task.CompletedTask : Tasks.ArrangeAsync(task, index);
    }
}
