using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Todo;

/// <summary>The views over all tasks and the lists, each with its open tasks.</summary>
public sealed partial class TaskPlaces : IDisposable
{
    private static readonly (TaskPlace Place, string Icon)[] Views =
        [(TaskPlace.MyDay, "sun"), (TaskPlace.Important, "star"), (TaskPlace.Planned, "calendar"), (TaskPlace.Assigned, "person"), (TaskPlace.All, "tasks")];

    private Question? asking;
    private Guid? dropTarget;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private IFlaggedMailService Flagged { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback<TaskPlace> Select { get; set; }

    /// <summary>The flagged messages are wanted, which are no tasks.</summary>
    [Parameter] public EventCallback FlaggedSelected { get; set; }

    /// <summary>A task was dropped on this list.</summary>
    [Parameter] public EventCallback<Guid> Dropped { get; set; }

    /// <summary>Somebody wants to share this list.</summary>
    [Parameter] public EventCallback<TaskListSummary> Shared { get; set; }

    /// <summary>Somebody wants a list of a colleague.</summary>
    [Parameter] public EventCallback SharedWanted { get; set; }

    private IReadOnlyList<MenuItem> AddItems =>
        [new("tasks.list.new", Text["Share.list.new"], AskForList, "tasks"), new("tasks.list.addShared", Text["Share.list.add"], () => SharedWanted.InvokeAsync(), "people")];

    private sealed record Question(string Title, string Confirm, string Value, Func<string, Task> Answer);

    public void Dispose()
    {
        Tasks.Changed -= Refresh;
        Flagged.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Tasks.Changed += Refresh;
        Flagged.Changed += Refresh;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private bool IsOpen(TaskPlace place) => !Flagged.IsShown && Tasks.Search.Length == 0 && Tasks.Place == place;

    private IReadOnlyList<MenuItem> ItemsOf(TaskListSummary list) =>
    [
        new("tasks.list.rename", Text["Todo.RenameList"], () => Ask(new(Text["Todo.RenameList"], Text["Save"], list.Name, name => Tasks.ChangeListAsync(list.CalendarId, new(Name: name)))), "compose"),
        new("tasks.list.default", Text[list.IsDefault ? "Todo.IsDefaultList" : "Todo.DefaultList"], () => Tasks.ChangeListAsync(list.CalendarId, new(IsDefaultTaskList: true)),
            IsChecked: list.IsDefault, IsDisabled: list.IsDefault || !list.CanWrite),
        .. list.CanShare ? [new MenuItem("tasks.list.share", Text["Share.menu"], () => Shared.InvokeAsync(list), "people")]

            // Whoever looks for it learns why it is not there. It depends on the server and not on the list.
            : list.Owner is null && Tasks.SharingAccount is null ? [new MenuItem("tasks.list.share", Text["Share.notHere"], () => Task.CompletedTask, "people", IsDisabled: true)] : Array.Empty<MenuItem>(),
        list.CanLeave ? new("tasks.list.leave", Text["Share.leave"], () => LeaveAsync(list), "trash")
            : new("tasks.list.delete", Text["Todo.DeleteList"], () => DeleteAsync(list), "trash", IsDisabled: !list.CanManage),
        .. TaskColours.All.Select((colour, index) => new MenuItem($"tasks.list.colour.{colour.Key}", Text[$"Todo.Colour.{colour.Key}"],
            () => Tasks.ChangeListAsync(list.CalendarId, new(Color: colour.Colour)), Colour: colour.Colour, StartsGroup: index == 0,
            IsChecked: string.Equals(list.Color, colour.Colour, StringComparison.OrdinalIgnoreCase) ? true : null))
    ];

    private Task AskForList() => AskForListIn(null);

    private Task AskForListIn(Guid accountId) => AskForListIn((Guid?)accountId);

    private Task AskForListIn(Guid? accountId) => Ask(new(Text["Todo.NewList"], Text["Create"], "", name =>
        Tasks.CreateListAsync(name, TaskColours.All[Tasks.Lists.Count % TaskColours.All.Count].Colour, accountId)));

    private async Task LeaveAsync(TaskListSummary list)
    {
        if (await Shell.ConfirmAsync(Text["Share.leave"], Text.Format("Share.leave.question", list.Name, list.Owner), Text["Share.leave"]))
        {
            await Tasks.DeleteListAsync(list.CalendarId);
        }
    }

    private async Task DeleteAsync(TaskListSummary list)
    {
        if (await Shell.ConfirmAsync(Text["Todo.DeleteList"], Text.Format("Todo.DeleteListQuestion", list.Name), Text["Todo.DeleteList"]))
        {
            await Tasks.DeleteListAsync(list.CalendarId);
        }
    }

    private Task Ask(Question question)
    {
        asking = question;

        // Called from an entry of a menu, which renders only itself.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task AnswerAsync(string value)
    {
        var question = asking!;
        asking = null;
        return question.Answer(value);
    }

    private Task DropAsync(TaskListSummary list)
    {
        dropTarget = null;
        return list.CanWrite ? Dropped.InvokeAsync(list.CalendarId) : Task.CompletedTask;
    }
}
