using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>What stands in the way of changing rules, automatic replies and forwarding, and the way out of it.</summary>
public sealed partial class FilterNotice : IDisposable
{
    private ElementReference keepChoice;
    private bool isAsking;
    private bool keepsPrevious = true;
    private bool focusesChoice;

    [Inject] private IFilterService Filters { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>False where a form shows the errors at its fields and says the rest itself.</summary>
    [Parameter] public bool ShowsFieldErrors { get; set; } = true;

    /// <summary>Opens the way to make rules of SOGo's filters. Not offered where nobody listens.</summary>
    [Parameter] public EventCallback TakesFromSogo { get; set; }

    private bool OffersSogo => TakesFromSogo.HasDelegate && State is RuleStates.ForeignActive or RuleStates.ManagedInactive && Filters.Rules!.Backend.ActiveScriptName == "sogo";

    private string? State => Filters.Rules?.Backend.State;

    public void Dispose() => Filters.Changed -= Refresh;

    protected override void OnInitialized() => Filters.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesChoice)
        {
            focusesChoice = false;
            await keepChoice.FocusAsync();
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private string FailureText(FilterFailure failure)
    {
        var text = RuleErrors.Describe(Text, failure);
        return failure.RuleId is { } id && Filters.Rules?.Items.FirstOrDefault(rule => rule.Id == id) is { } rule ? $"{text} ({rule.Name})" : text;
    }

    /// <summary>Asks first if another program's filters are involved that the person has not decided about yet.</summary>
    private Task BeginAsync()
    {
        var rules = Filters.Rules!;
        if (rules.Backend.ActiveScriptName is null || rules.Backend.ActiveScriptName == rules.PreviousScript?.Name)
        {
            return TakeOverAsync(null);
        }

        (isAsking, focusesChoice) = (true, true);
        return Task.CompletedTask;
    }

    private async Task TakeOverAsync(bool? includePrevious)
    {
        // Where both would send automatic replies, one has to go, and only the person can say which.
        isAsking = !await Filters.TakeOverAsync(includePrevious) && (isAsking || RuleErrors.IsAboutTwoReplies(Filters.Failure));
    }
}
