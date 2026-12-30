using Cowlook.Client.Components.Settings;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Help;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>What one paragraph of the guide says. The path to a page of the settings leads there, if the operator offers that page.</summary>
public sealed partial class HelpParagraph
{
    [Inject] private IQuarantineService Quarantine { get; set; } = default!;
    [Inject] private ITemporaryAddressService Temporary { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public HelpBlock Block { get; set; } = default!;

    /// <summary>Raised with the name of the page.</summary>
    [Parameter] public EventCallback<string> SettingsWanted { get; set; }

    private string? PageOf(HelpRun run) =>
        run.Kind == HelpRunKind.Strong && SettingsDialog.FindPage(Text, run.Text) is { } page && SettingsDialog.IsOffered(page, Quarantine, Temporary) ? page : null;
}
