using Cowlook.Client.Components.Common;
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
    private bool showsPlaces, showsSuggestions, opensShared;
    private TaskListSummary? sharedList;
    private int sharingVersion;
    private string? colleague;
    private TaskSummary? dragged;
    private TaskBoard? board;
    private TaskPane? pane;
    private FlaggedMail? flaggedMail;
    private SearchField? searchBox;
    private ElementReference placesButton, placesClose;
    private Func<ValueTask>? focusAfterRender;

    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private IFlaggedMailService Flagged { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose()
    {
        Tasks.Changed -= Refresh;
        Tasks.Leave();
        Flagged.Leave();
        Shell.Leave(this);
        Shell.Report(null);
        Shell.Cover(this, false);
    }

    protected override Task OnInitializedAsync()
    {
        Tasks.Changed += Refresh;
        Shell.Enter(this, ShortcutAsync);
        return Task.WhenAll(Tasks.OpenAsync(), Flagged.OpenAsync());
    }

    /// <summary>A task that shall be open, as the link of a reminder says. Text, because anything can stand in an address.</summary>
    [SupplyParameterFromQuery(Name = "task")] private string? Wanted { get; set; }

    /// <summary>A colleague who shares a list, as the link in a message says.</summary>
    [SupplyParameterFromQuery(Name = "share")] private string? WantedShare { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (WantedShare is { } owner)
        {
            Navigation.NavigateTo("tasks", replace: true);
            OpenShared(owner);
            return;
        }

        if (Wanted is not { } wanted)
        {
            return;
        }

        // Out of the address at once. The same reminder can then be clicked again, and a reload shows what was open last.
        Navigation.NavigateTo("tasks", replace: true);
        (showsPlaces, showsSuggestions, Flagged.IsShown) = (false, false, false);

        // An id that is none is treated like one that is gone.
        if (await Tasks.ShowTaskAsync(Guid.TryParse(wanted, out var id) ? id : Guid.Empty))
        {
            focusAfterRender = () => pane?.FocusAsync() ?? ValueTask.CompletedTask;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        Shell.Cover(this, showsPlaces || sharedList is not null || opensShared);
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task ShowAsync(TaskPlace place)
    {
        (showsPlaces, showsSuggestions, Flagged.IsShown) = (false, false, false);
        focusAfterRender = () => board?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        return Tasks.ShowAsync(place);
    }

    private void ShowFlagged()
    {
        (showsPlaces, showsSuggestions, Flagged.IsShown) = (false, false, true);
        Tasks.CloseSelected();
        focusAfterRender = () => flaggedMail?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    private Task SearchAsync(string text)
    {
        // The search looks for tasks.
        (showsSuggestions, Flagged.IsShown) = (false, false);
        return Tasks.SearchAsync(text);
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

    private void ShareList(TaskListSummary list) => (showsPlaces, sharedList) = (false, list);

    private void OpenShared(string? owner) => (showsPlaces, opensShared, colleague) = (false, Tasks.SharingAccount is not null, owner);

    private void CloseSharing() => (sharedList, opensShared, colleague, sharingVersion) = (null, false, null, sharingVersion + 1);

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
                await searchBox!.FocusAsync();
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
