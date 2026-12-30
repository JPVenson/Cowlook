using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class LanguageSettingsPage
{
    private static readonly DateOnly Example = new(2026, 12, 31);

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    /// <summary>With the offset of today, because that is how people check that they have found the right one.</summary>
    private IReadOnlyList<(string Id, string Offset)> Zones { get; set; } = [];

    protected override void OnInitialized() => Zones = ZoneChoices.At(Clock.GetUtcNow());

    private async Task SetLanguageAsync(string value)
    {
        await Settings.SetLanguageAsync(value);
        await Changed.InvokeAsync();
    }

    /// <summary>Everything that was worked out before is in the old zone, so the page starts anew.</summary>
    private async Task SetZoneAsync(string value)
    {
        await Settings.SetGeneralAsync(new(TimeZone: value));
        if (!Settings.HasWriteError)
        {
            Navigation.Refresh(forceReload: true);
        }
    }
}
