using System.Text.Json;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Name, conditions, actions and exceptions of one rule, step by step as in Outlook on the web.</summary>
public sealed partial class RuleEditor : IDisposable
{
    private readonly List<Row<RuleCondition>> conditions = [];
    private readonly List<Row<RuleCondition>> exceptions = [];
    private readonly List<Row<RuleAction>> actions = [];
    private ElementReference nameInput;
    private string name = "";
    private string match = "all";
    private bool stops = true;
    private FilterFailure? failure;
    private string? conflict;
    private IReadOnlyList<string> outside = [];
    private Func<ValueTask>? focusAfterRender;

    [Inject] private IFilterService Filters { get; set; } = default!;

    [Inject] private IAccountService Accounts { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    /// <summary>The rule as it was opened. Without an id it is a new one.</summary>
    [Parameter, EditorRequired] public RuleEntry Rule { get; set; } = default!;

    [Parameter] public EventCallback Closed { get; set; }

    private RuleAbilities Abilities => Filters.Rules!.Abilities;

    private bool IsForAll => conditions.Any(row => row.Value?.Type == RuleConditionTypes.All);

    public void Dispose()
    {
        Guard.IsDirty = false;
        Filters.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Filters.Changed += Refresh;
        (name, match, stops) = (Rule.Name, Rule.Match, Rule.StopProcessing);
        conditions.AddRange(Rule.Conditions.Select(condition => new Row<RuleCondition>(condition)));
        exceptions.AddRange(Rule.Exceptions.Select(condition => new Row<RuleCondition>(condition)));
        actions.AddRange(Rule.Actions.Select(action => new Row<RuleAction>(action)));

        // A new rule shows at once where to begin.
        if (conditions.Count == 0)
        {
            conditions.Add(new(null));
        }

        if (actions.Count == 0)
        {
            actions.Add(new(null));
        }

        focusAfterRender = () => nameInput.FocusAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private static FieldError Missing(string member) => new(member, "required", "");

    /// <summary>What a person can change. A folder that was renamed is still the same.</summary>
    private static string Describe(RuleEntry rule) => JsonSerializer.Serialize(
        new RuleSetUpdate([rule with { Warnings = null, Actions = [.. rule.Actions.Select(action => action with { FolderPath = null })] }]),
        CowlookJsonContext.Default.RuleSetUpdate);

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private string? ErrorAt(string member) => RuleErrors.At(Text, failure, member);

    private void Touch() => Guard.IsDirty = true;

    private void SetMatch(string value)
    {
        match = value;
        Touch();
    }

    private void Add<T>(List<Row<T>> rows)
        where T : class
    {
        var row = new Row<T>(null);
        rows.Add(row);
        focusAfterRender = () => row.FocusAsync();
        Touch();
    }

    private void Remove<T>(List<Row<T>> rows, Row<T> row)
        where T : class
    {
        var index = rows.IndexOf(row);
        rows.RemoveAt(index);

        // Pointers of errors count the rows, so they are wrong now.
        failure = null;
        focusAfterRender = rows.Count == 0 ? null : () => rows[Math.Max(index - 1, 0)].FocusAsync();
        Touch();
    }

    private void ChangeCondition(Row<RuleCondition> row, RuleCondition value)
    {
        if (value.Type == RuleConditionTypes.All)
        {
            conditions.RemoveAll(other => other != row);
        }

        Change(row, value, $"/conditions/{conditions.IndexOf(row)}");
    }

    private void ChangeException(Row<RuleCondition> row, RuleCondition value) => Change(row, value, $"/exceptions/{exceptions.IndexOf(row)}");

    private void ChangeAction(Row<RuleAction> row, RuleAction value) => Change(row, value, $"/actions/{actions.IndexOf(row)}");

    private void Change<T>(Row<T> row, T value, string path)
        where T : class
    {
        row.Value = value;
        Correct(path);
    }

    private void Rename(string value)
    {
        name = value;
        Correct("/name");
    }

    /// <summary>Somebody is changing this member, so what was said about it is out of date.</summary>
    private void Correct(string path)
    {
        failure = failure?.Without(path);
        Touch();
    }

    private RuleEntry Build() => Rule with
    {
        Name = name.Trim(),
        Match = conditions.Count > 1 ? match : "all",
        Conditions = [.. conditions.Select(row => row.Value).OfType<RuleCondition>()],
        Exceptions = [.. exceptions.Select(row => row.Value).OfType<RuleCondition>()],
        Actions = [.. actions.Select(row => row.Value).OfType<RuleAction>()],
        StopProcessing = stops,
        Warnings = null
    };

    /// <summary>What the server would refuse anyway, without the way there. The rest is left to it.</summary>
    private FilterFailure? Check()
    {
        List<FieldError> errors = [];
        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(Missing("/name"));
        }

        errors.AddRange(Unfinished(conditions, "/conditions").Concat(Unfinished(exceptions, "/exceptions")).Concat(Unfinished(actions, "/actions")));
        errors.AddRange(conditions.Count == 0 ? [Missing("/conditions")] : []);
        errors.AddRange(actions.Count == 0 ? [Missing("/actions")] : []);
        errors.AddRange(actions.Index().Where(row => row.Item.Value is { Type: RuleActionTypes.MoveToFolder or RuleActionTypes.CopyToFolder, FolderId: null })
            .Select(row => new FieldError($"/actions/{row.Index}/folderId", "folder-not-found", "")));
        errors.AddRange(actions.Index().Where(row => row.Item.Value is { Type: RuleActionTypes.Categorize, Category: null or "" }).Select(row => Missing($"/actions/{row.Index}/category")));
        return errors.Count == 0 ? null : new(ProblemCodes.ValidationFailed, null, errors, null, null);

        static IEnumerable<FieldError> Unfinished<T>(List<Row<T>> rows, string list)
            where T : class => rows.Index().Where(row => row.Item.Value is null).Select(row => Missing($"{list}/{row.Index}"));
    }

    /// <summary>Whether somebody else has changed or deleted the rule since it was opened.</summary>
    private bool HasChangedElsewhere() => Rule.Id is not null
        && (Filters.Rules?.Items.FirstOrDefault(rule => rule.Id == Rule.Id) is not { } current || Describe(current) != Describe(Rule));

    private Task SaveAsync(bool overwrites = false)
    {
        (failure, outside, conflict) = (Check(), [], null);
        if (failure is not null)
        {
            focusAfterRender = failure.Find("/name") is null ? null : () => nameInput.FocusAsync();
            return Task.CompletedTask;
        }

        // The list behind the editor follows changes of others, so the server would not notice this.
        if (!overwrites && HasChangedElsewhere())
        {
            conflict = "RuleConflictSame";
            return Task.CompletedTask;
        }

        // Sending mail out of the house is asked once, when it is new.
        var before = Rule.Actions.SelectMany(action => action.Recipients ?? []);
        outside = RuleErrors.Outside(Build().Actions.SelectMany(action => action.Recipients ?? []).Except(before, StringComparer.OrdinalIgnoreCase), Accounts.Find(Filters.AccountId)?.Address ?? "");
        return outside.Count > 0 ? Task.CompletedTask : WriteAsync();
    }

    private async Task WriteAsync()
    {
        (outside, conflict) = ([], null);
        if (await Filters.SaveRuleAsync(Build()))
        {
            await Closed.InvokeAsync();
            return;
        }

        failure = Filters.Failure;
        if (failure?.Code == ProblemCodes.StateMismatch)
        {
            conflict = HasChangedElsewhere() ? "RuleConflictSame" : "RuleConflictOther";
        }

        Filters.ForgetFailure();
    }

    /// <summary>A line of the form. It stays the same object while its content changes, so that it keeps its place and focus.</summary>
    private sealed class Row<T>(T? value)
        where T : class
    {
        public T? Value { get; set; } = value;

        public ComponentBase? Component { get; set; }

        public ValueTask FocusAsync() => Component switch
        {
            RuleConditionRow condition => condition.FocusAsync(),
            RuleActionRow action => action.FocusAsync(),
            _ => ValueTask.CompletedTask
        };
    }
}
