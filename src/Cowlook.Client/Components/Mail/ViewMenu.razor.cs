using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>The settings of the mail page people change most, where they see what happens (specs/ui-02, section 6.6).</summary>
public sealed partial class ViewMenu
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    // The page around it renders anew when a setting has changed.
    private IReadOnlyList<MenuItem> Items =>
    [
        Choice("view.pane.right", "ViewPaneRight", Settings.ReadingPosition == "right", () => Settings.SetReadingPositionAsync("right")),
        Choice("view.pane.bottom", "ViewPaneBottom", Settings.ReadingPosition == "bottom", () => Settings.SetReadingPositionAsync("bottom")),
        Choice("view.pane.hidden", "ViewPaneHidden", Settings.ReadingPosition == "hidden", () => Settings.SetReadingPositionAsync("hidden")),
        Choice("view.density.roomy", "ViewRoomy", Settings.Density == "roomy", () => Settings.SetDensityAsync("roomy"), startsGroup: true),
        Choice("view.density.cozy", "ViewCozy", Settings.Density == "cozy", () => Settings.SetDensityAsync("cozy")),
        Choice("view.density.compact", "ViewCompact", Settings.Density == "compact", () => Settings.SetDensityAsync("compact")),
        Choice("view.preview.0", "ViewPreviewOff", Settings.PreviewLines == 0, () => Settings.SetPreviewLinesAsync(0), startsGroup: true),
        Choice("view.preview.1", "ViewPreviewOne", Settings.PreviewLines == 1, () => Settings.SetPreviewLinesAsync(1)),
        Choice("view.preview.2", "ViewPreviewTwo", Settings.PreviewLines == 2, () => Settings.SetPreviewLinesAsync(2)),
        .. Settings.Theme == "light" ? Array.Empty<MenuItem>()
            : [Choice("view.lightReadingPane", "LightReadingPane", Settings.LightReadingPane, () => Settings.SetLightReadingPaneAsync(!Settings.LightReadingPane), startsGroup: true)],
        new("view.sync", Text["SyncNow"], Mail.SynchroniseAsync, "refresh", StartsGroup: true),
        new("view.openSettings", Text["ViewSettings"], OpenSettings, "settings")
    ];

    private MenuItem Choice(string command, string label, bool isOn, Func<Task> run, bool startsGroup = false) =>
        new(command, Text[label], run, IsChecked: isOn, StartsGroup: startsGroup);

    private Task OpenSettings()
    {
        Shell.OpenSettings("list");
        return Task.CompletedTask;
    }
}
