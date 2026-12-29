using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Several actions under one name, for messages that always get the same treatment (specs/ui-04, section 12.7).</summary>
public sealed partial class QuickStepsSettingsPage : IDisposable
{
    private const string FirstKind = "markRead";

    private QuickStep? edited;
    private string name = "";
    private List<QuickStepAction> actions = [];
    private ElementReference nameField;
    private bool focusesName;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    private bool CanSave => name.Trim().Length > 0 && QuickSteps.IsComplete(actions);

    /// <summary>Folders somebody can put messages into.</summary>
    private IReadOnlyList<FolderSummary> Folders => [.. Mail.Folders.Where(folder => folder.CanInsert || !folder.IsSelectable)];

    public void Dispose()
    {
        Settings.Changed -= Refresh;
        Guard.IsDirty = false;
    }

    protected override void OnInitialized() => Settings.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesName)
        {
            focusesName = false;
            await nameField.FocusAsync();
        }
    }

    private void Edit(QuickStep step) => (edited, name, actions, focusesName) = (step, step.Name, [.. step.Actions], true);

    private void Close() => (edited, Guard.IsDirty) = (null, false);

    private void Note() => Guard.IsDirty = true;

    private void Change(int index, QuickStepAction action)
    {
        actions[index] = action;
        Note();
    }

    private void Add()
    {
        actions.Add(QuickSteps.Create(actions.Any(action => action.TakesAway) ? "flag" : "move"));
        Note();
    }

    private void Remove(int index)
    {
        actions.RemoveAt(index);
        Note();
    }

    private async Task SaveAsync()
    {
        if (!CanSave || edited is not { } step)
        {
            return;
        }

        var changed = step with { Name = name.Trim(), Actions = QuickSteps.Order(actions) };
        Close();
        await Settings.SetQuickStepsAsync(Settings.QuickSteps.Any(other => other.Id == step.Id) ? [.. Settings.QuickSteps.Select(other => other.Id == step.Id ? changed : other)] : [.. Settings.QuickSteps, changed]);
    }

    private async Task DeleteAsync(QuickStep step)
    {
        if (await Shell.ConfirmAsync(Text.Format("QuickSteps.deleteQuestion", step.Name), null, Text["Delete"]))
        {
            await Settings.SetQuickStepsAsync([.. Settings.QuickSteps.Where(other => other.Id != step.Id)]);
        }
    }

    private Task MoveAsync(int index, int offset)
    {
        var steps = Settings.QuickSteps.ToList();
        (steps[index], steps[index + offset]) = (steps[index + offset], steps[index]);
        return Settings.SetQuickStepsAsync(steps);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
