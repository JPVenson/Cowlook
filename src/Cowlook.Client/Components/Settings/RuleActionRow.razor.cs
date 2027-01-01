using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>One action in the rule editor.</summary>
public sealed partial class RuleActionRow
{
    private ElementReference select;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Null until somebody has chosen what to do.</summary>
    [Parameter, EditorRequired] public RuleAction? Action { get; set; }

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    [Parameter, EditorRequired] public RuleAbilities Abilities { get; set; } = default!;

    [Parameter] public FilterFailure? Failure { get; set; }

    /// <summary>JSON Pointer of this action inside the rule.</summary>
    [Parameter, EditorRequired] public string Path { get; set; } = "";

    [Parameter] public EventCallback<RuleAction> Changed { get; set; }

    [Parameter] public EventCallback Removed { get; set; }

    /// <summary>An error of the action as a whole, and not of one of its fields.</summary>
    private string? OwnError => Failure?.Errors.FirstOrDefault(error => error.Pointer == Path || error.Pointer == $"{Path}/type") is { } error
        ? Text[$"Error.{error.Code}"] : null;

    public ValueTask FocusAsync() => select.FocusAsync();

    private Task ChooseAsync(ChangeEventArgs args) => Changed.InvokeAsync(RuleChoices.Create((string)args.Value!, Action));
}
