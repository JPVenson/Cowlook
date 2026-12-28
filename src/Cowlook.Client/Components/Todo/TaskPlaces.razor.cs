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
        new("tasks.list.delete", Text["Todo.DeleteList"], () => DeleteAsync(list), "trash", IsDisabled: !list.CanManage),
        .. TaskColours.All.Select((colour, index) => new MenuItem($"tasks.list.colour.{colour.Key}", Text[$"Todo.Colour.{colour.Key}"],
            () => Tasks.ChangeListAsync(list.CalendarId, new(Color: colour.Colour)), Colour: colour.Colour, StartsGroup: index == 0,
            IsChecked: string.Equals(list.Color, colour.Colour, StringComparison.OrdinalIgnoreCase) ? true : null))
    ];

    private Task AskForList() => Ask(new(Text["Todo.NewList"], Text["Create"], "", name =>
        Tasks.CreateListAsync(name, TaskColours.All[Tasks.Lists.Count % TaskColours.All.Count].Colour)));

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
