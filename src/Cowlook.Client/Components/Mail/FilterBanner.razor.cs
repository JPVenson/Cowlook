using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>
/// Says above the inbox that the rules of the person do not run. Nobody would look for the reason in the settings, they would only
/// wonder why their mail is not sorted (specs/ui-02, section 10.4).
/// </summary>
public sealed partial class FilterBanner : IDisposable
{
    [Inject] private IFilterService Filters { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    /// <summary>What to say, and the page of the settings that helps.</summary>
    private (string Text, string Page)? Trouble => Filters.Rules switch
    {
        { Backend.State: RuleStates.ManagedInactive } => ("BannerRulesInactive", "rules"),
        { Backend.State: RuleStates.ModifiedExternally } => ("BannerRulesChanged", "rules"),
        { Warnings: var warnings } when warnings.Contains("two-replies") => ("BannerTwoReplies", "replies"),
        _ => null
    };

    public void Dispose() => Filters.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Filters.Changed += Refresh;
        return Filters.WatchAsync();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
