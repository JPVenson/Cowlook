using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>One condition or exception in the rule editor.</summary>
public sealed partial class RuleConditionRow
{
    private const long Kilobyte = 1024;
    private const long Megabyte = 1024 * Kilobyte;

    private ElementReference select;
    private long unit = Megabyte;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Null until somebody has chosen what it is about.</summary>
    [Parameter, EditorRequired] public RuleCondition? Condition { get; set; }

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    [Parameter, EditorRequired] public RuleAbilities Abilities { get; set; } = default!;

    /// <summary>Whether it can be "all messages", which is no exception and stands alone.</summary>
    [Parameter] public bool AllowsAll { get; set; }

    [Parameter] public FilterFailure? Failure { get; set; }

    /// <summary>JSON Pointer of this condition inside the rule.</summary>
    [Parameter, EditorRequired] public string Path { get; set; } = "";

    [Parameter] public EventCallback<RuleCondition> Changed { get; set; }

    [Parameter] public EventCallback Removed { get; set; }

    private string Key => Condition is null ? "" : RuleChoices.KeyOf(Condition);

    /// <summary>An error of the condition as a whole, and not of one of its fields.</summary>
    private string? OwnError => Failure?.Errors.FirstOrDefault(error => error.Pointer == Path || error.Pointer == $"{Path}/type" || error.Pointer == $"{Path}/scope") is { } error
        ? Text[$"Error.{error.Code}"] : null;

    public ValueTask FocusAsync() => select.FocusAsync();

    protected override void OnInitialized()
    {
        // Whole megabytes are shown as such, everything else in the smaller unit.
        if ((Condition?.MinBytes ?? 0) % Megabyte != 0 || (Condition?.MaxBytes ?? 0) % Megabyte != 0)
        {
            unit = Kilobyte;
        }
    }

    private string? ErrorAt(string member) => RuleErrors.At(Text, Failure, $"{Path}/{member}");

    private string Amount(long bytes) => ((decimal)bytes / unit).ToString("0.###", CultureInfo.InvariantCulture);

    private Task ChooseAsync(ChangeEventArgs args) => Changed.InvokeAsync(RuleChoices.Create((string)args.Value!, Condition));

    private Task SetSizeAsync(ChangeEventArgs args, bool isLeast)
    {
        var bytes = decimal.TryParse(args.Value as string, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount is > 0 and < 100_000
            ? (long)Math.Round(amount * unit) : 0;
        return Changed.InvokeAsync(isLeast ? Condition! with { MinBytes = bytes } : Condition! with { MaxBytes = bytes });
    }

    /// <summary>Keeps the numbers, because somebody who corrects the unit has meant them.</summary>
    private Task ChangeUnitAsync(ChangeEventArgs args)
    {
        var (before, after) = (unit, long.Parse((string)args.Value!, CultureInfo.InvariantCulture));
        unit = after;
        return Changed.InvokeAsync(Condition! with { MinBytes = Condition.MinBytes / before * after, MaxBytes = Condition.MaxBytes / before * after });
    }
}
