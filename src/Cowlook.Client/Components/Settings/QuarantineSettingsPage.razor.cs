using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>What the spam filter has held back: looked at as text, delivered after all, or deleted (specs/ui-04, section 13).</summary>
public sealed partial class QuarantineSettingsPage : IDisposable
{
    private int? open;
    private QuarantinePreview? preview;
    private bool isBusy;
    private int released;

    [Inject] private IQuarantineService Quarantine { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose() => Quarantine.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Quarantine.Changed += Refresh;
        return Quarantine.LoadAsync();
    }

    private async Task ShowAsync(QuarantineItem item)
    {
        if (open == item.Id)
        {
            open = null;
            return;
        }

        (open, preview) = (item.Id, null);
        var found = await Quarantine.PreviewAsync(item.Id);

        // Somebody may have opened another one meanwhile.
        preview = open == item.Id ? found : preview;
    }

    private async Task ReleaseAsync(QuarantineItem item)
    {
        if (await Shell.ConfirmAsync(Text["Quarantine.release.title"], Text["Quarantine.release.question"], Text["Quarantine.release"]))
        {
            isBusy = true;
            released = await Quarantine.ReleaseAsync([item.Id]);
            isBusy = false;
        }
    }

    private async Task DeleteAsync(IReadOnlyCollection<int> ids)
    {
        (isBusy, released) = (true, 0);
        await Quarantine.DeleteAsync(ids);
        isBusy = false;
    }

    private async Task DeleteAllAsync()
    {
        if (await Shell.ConfirmAsync(Text["Quarantine.deleteAll"], Text["Quarantine.deleteAll.question"], Text["Delete"]))
        {
            await DeleteAsync([.. (Quarantine.Items ?? []).Select(item => item.Id)]);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
