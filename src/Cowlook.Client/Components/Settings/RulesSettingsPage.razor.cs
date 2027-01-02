using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>The list of rules. Every change in it is saved at once.</summary>
public sealed partial class RulesSettingsPage : IDisposable
{
    private readonly Dictionary<object, ElementReference> upButtons = [];
    private readonly Dictionary<object, ElementReference> downButtons = [];
    private ElementReference title;
    private ElementReference confirm;
    private RuleEntry? editing;
    private Question? question;
    private Guid? running;
    private string announcement = "";
    private int switchVersion;
    private bool takesFromSogo;
    private Func<ValueTask>? focusAfterRender;

    [Inject] private IFilterService Filters { get; set; } = default!;

    [Inject] private IMailService Mail { get; set; } = default!;

    [Inject] private ICategoryService Categories { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>A rule to begin with, for example one made from a message.</summary>
    [Parameter] public RuleEntry? Draft { get; set; }

    /// <summary>Raised when the draft is open, so that it does not open again.</summary>
    [Parameter] public EventCallback DraftTaken { get; set; }

    /// <summary>Opens another page of the settings.</summary>
    [Parameter] public EventCallback<string> OpenPage { get; set; }

    private string? State => Filters.Rules?.Backend.State;

    private RuleText Sentences => new(Text, id => Mail.Folders.FirstOrDefault(folder => folder.Id == id) is { } folder ? Text.FolderName(folder, Mail.Folders) : null, keyword => Text.CategoryName(keyword, Categories.Items));

    private IReadOnlyList<MenuItem> MenuItems
    {
        get
        {
            List<MenuItem> items = [];
            if (Filters is { CanEdit: true, Rules.HasPreviousVersion: true })
            {
                items.Add(new("rules.undo", Text["RulesUndo"], () => Ask(new(Text["RulesUndoQuestion"], Text["RulesGoOn"], Filters.RestoreAsync)), "back"));
            }

            if (Filters is { CanEdit: true, Rules.PreviousScript: { IsMissing: false } previous })
            {
                items.Add(new("rules.release", Text["RulesRelease"], () => Ask(new(Text.Format("RulesReleaseQuestion", previous.Name), Text["RulesGoOn"], Filters.ReleaseAsync)), "exit"));
            }

            return items;
        }
    }

    public void Dispose()
    {
        Filters.Changed -= Refresh;
        Categories.Changed -= Refresh;
    }

    protected override async Task OnInitializedAsync()
    {
        Filters.Changed += Refresh;
        Categories.Changed += Refresh;
        await Filters.LoadAsync();
        if (Draft is { } draft && Filters.CanEdit)
        {
            editing = draft;
        }

        await DraftTaken.InvokeAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private static object KeyOf(RuleEntry rule) => rule.Id ?? (object)rule;

    /// <summary>A rule that was just made has no id until the server has answered.</summary>
    private static bool IsSame(RuleEntry left, RuleEntry right) => left.Id is null ? ReferenceEquals(left, right) : left.Id == right.Id;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private IReadOnlyList<MenuItem> ItemsOf(RuleEntry rule) =>
    [
        .. rule.Id is { } id ? [new MenuItem("rules.run", Text["RuleRun"], () => Run(id), "refresh")] : Array.Empty<MenuItem>(),
        new("rules.duplicate", Text["RuleDuplicate"], () => DuplicateAsync(rule), "drafts"),
        new("rules.delete", Text["RuleDelete"], () => Ask(new(Text.Format("RuleDeleteQuestion", rule.Name), Text["Delete"], () => DeleteAsync(rule), rule.Id)), "trash",
            StartsGroup: true)
    ];

    private void Add() => Edit(new("", true, "all", [], [], [], StopProcessing: true));

    private void Edit(RuleEntry rule)
    {
        Filters.ForgetFailure();
        (editing, question, running, announcement) = (rule, null, null, "");
    }

    private void CloseEditor()
    {
        editing = null;
        focusAfterRender = () => title.FocusAsync();
    }

    private Task Run(Guid ruleId)
    {
        (running, question) = (ruleId, null);
        StateHasChanged();
        return Task.CompletedTask;
    }

    private void CloseRun()
    {
        running = null;
        focusAfterRender = () => title.FocusAsync();
    }

    private Task Ask(Question asked)
    {
        question = asked;
        focusAfterRender = () => confirm.FocusAsync();

        // A menu calls this, and that alone does not draw the page again.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task AnswerAsync()
    {
        var asked = question!;
        question = null;
        focusAfterRender = () => title.FocusAsync();
        await asked.Answer();
    }

    private Task<bool> ToggleAsync(RuleEntry rule, bool isOn) =>
        Filters.SaveRulesAsync([.. Filters.Rules!.Items.Select(item => IsSame(item, rule) ? item with { Enabled = isOn } : item)]);

    private async Task MoveAsync(RuleEntry rule, int index, int offset)
    {
        var count = Filters.Rules!.Items.Count;
        announcement = "";
        if (index + offset == 0 || index + offset == count - 1)
        {
            // The pressed button has nothing to do any more at the end of the list, and would take the focus with it.
            var other = offset < 0 ? downButtons : upButtons;
            focusAfterRender = () => other.TryGetValue(KeyOf(rule), out var button) ? button.FocusAsync() : ValueTask.CompletedTask;
        }

        if (await Filters.MoveRuleAsync(rule, offset))
        {
            announcement = Text.Format("RuleMoved", rule.Name, index + offset + 1, count);
        }
    }

    private Task<bool> DeleteAsync(RuleEntry rule) => Filters.SaveRulesAsync([.. Filters.Rules!.Items.Where(item => !IsSame(item, rule))]);

    /// <summary>The copy stands below the original and is switched off, so that nothing happens twice.</summary>
    private Task<bool> DuplicateAsync(RuleEntry rule)
    {
        var items = Filters.Rules!.Items.ToList();
        items.Insert(items.FindIndex(item => IsSame(item, rule)) + 1, rule with { Id = null, Name = Text.Format("RuleCopyOf", rule.Name), Enabled = false });
        return Filters.SaveRulesAsync(items);
    }

    private Task SwitchPreviousAsync(bool isOn)
    {
        if (isOn)
        {
            return Filters.SaveRulesAsync(Filters.Rules!.Items, includePrevious: true);
        }

        // The browser has moved the switch already. A new one shows what is really set until the answer comes.
        switchVersion++;
        return Ask(new(Text["PreviousOffQuestion"], Text["PreviousOff"], () => Filters.SaveRulesAsync(Filters.Rules!.Items, includePrevious: false)));
    }

    /// <param name="RuleId">The rule in whose place it is asked, or null for a question above the list.</param>
    private sealed record Question(string Text, string Confirm, Func<Task<bool>> Answer, Guid? RuleId = null);
}
