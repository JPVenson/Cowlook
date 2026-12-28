using Cowlook.Client.Components.Shell;
using Cowlook.Client.Components.Todo;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Pages;

/// <summary>The to-do list. A wide screen shows lists, tasks and details side by side, a phone one of them.</summary>
public sealed partial class TasksPage : IDisposable
{
    private bool showsPlaces, showsSuggestions;
    private TaskSummary? dragged;
    private TaskBoard? board;
    private TaskPane? pane;
    private ElementReference searchBox, placesButton, placesClose;
    private Func<ValueTask>? focusAfterRender;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose()
    {
        Tasks.Changed -= Refresh;
        Tasks.Leave();
        Shell.Shortcut = null;
        Shell.Report(null);
        Shell.Cover(false);
    }

    protected override Task OnInitializedAsync()
    {
        Tasks.Changed += Refresh;
        Shell.Shortcut = ShortcutAsync;
        return Tasks.OpenAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        Shell.Cover(showsPlaces);
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task ShowAsync(TaskPlace place)
    {
        (showsPlaces, showsSuggestions) = (false, false);
        focusAfterRender = () => board?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        return Tasks.ShowAsync(place);
    }

    private Task SearchAsync(ChangeEventArgs args)
    {
        showsSuggestions = false;
        return Tasks.SearchAsync(args.Value as string ?? "");
    }

    private Task OpenAsync(TaskSummary task)
    {
        focusAfterRender = () => pane?.FocusAsync() ?? ValueTask.CompletedTask;
        return Tasks.SelectAsync(task);
    }

    private void CloseDetails()
    {
        Tasks.CloseSelected();
        focusAfterRender = () => board?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    private void ToggleSuggestions()
    {
        // Details would stand where the suggestions are to appear.
        showsSuggestions = !showsSuggestions || Tasks.Selected is not null;
        Tasks.CloseSelected();
        if (!showsSuggestions)
        {
            focusAfterRender = () => board?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        }
    }

    private void OpenPlaces()
    {
        showsPlaces = true;
        focusAfterRender = () => placesClose.FocusAsync();
    }

    private void ClosePlaces()
    {
        showsPlaces = false;
        focusAfterRender = () => placesButton.FocusAsync();
    }

    private void ClosePlacesOnEscape(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            ClosePlaces();
        }
    }

    private Task DropAsync(Guid listId)
    {
        var task = dragged;
        dragged = null;
        return task is null || Tasks.Lists.FirstOrDefault(list => list.CalendarId == listId)?.AccountId != task.AccountId ? Task.CompletedTask : Tasks.MoveAsync(task, listId);
    }

    /// <summary>The same letters as in mail. Text fields keep their keys to themselves.</summary>
    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (args.CtrlKey || args.MetaKey || args.AltKey)
        {
            return;
        }

        switch (args.Key)
        {
            case "/":
                await searchBox.FocusAsync();
                break;
            case "n" when board is not null:
                await board.FocusInputAsync();
                break;
            case "Escape" when Tasks.Selected is not null:
                CloseDetails();
                break;
            case "Escape" when showsSuggestions:
                ToggleSuggestions();
                break;
        }
    }
}
