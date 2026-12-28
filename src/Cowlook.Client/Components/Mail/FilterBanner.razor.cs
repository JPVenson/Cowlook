using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>
/// Says above the inbox that the rules of the person do not run. Nobody would look for the reason in the settings, they would only
/// wonder why their mail is not sorted. It also says that mail is answered automatically, which is easily forgotten, and that it is sent on,
/// which is how somebody keeps reading along who once had the password (specs/ui-02, section 10.4).
/// </summary>
public sealed partial class FilterBanner : IDisposable
{
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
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

    private ReplyPeriod? ActiveReply => Filters.Rules?.AutomaticReply is { } period && period.Includes(Clock.GetUtcNow()) ? period : null;

    /// <summary>The forwarding takes everything, a rule only what fits it.</summary>
    private bool IsAllForwarded => Filters.Rules?.RedirectTargets.Any(entry => entry.Source == "forwarding") == true;

    private IReadOnlyList<string> Targets => [.. Filters.Rules?.RedirectTargets.Where(entry => !IsAllForwarded || entry.Source == "forwarding").Select(entry => entry.Address).Distinct(StringComparer.OrdinalIgnoreCase) ?? []];

    public void Dispose() => Filters.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Filters.Changed += Refresh;
        return Filters.WatchAsync();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
