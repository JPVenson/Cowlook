using System.Globalization;
using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

/// <summary>Addresses for people who should not have the real one (specs/ui-04, section 12.6a).</summary>
public sealed partial class TemporaryAddressSettingsPage : IDisposable
{
    /// <summary>0 stands for as long as somebody wants.</summary>
    private static readonly (int Days, string Label)[] Terms =
        [(1, "TemporaryAddresses.day"), (7, "TemporaryAddresses.week"), (30, "TemporaryAddresses.month"), (365, "TemporaryAddresses.year"), (0, "TemporaryAddresses.always")];

    private string purpose = "";
    private int days = 30;
    private bool isBusy;
    private string? copied;

    [Inject] private ITemporaryAddressService Addresses { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose() => Addresses.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Addresses.Changed += Refresh;
        return Addresses.LoadAsync();
    }

    private static int? ToTerm(int value) => value == 0 ? null : value;

    private IReadOnlyList<MenuItem> TermsFor(TemporaryMailAddress item) =>
        [.. Terms.Select(term => new MenuItem($"settings.temporary.extend.{term.Days}", Text[term.Label], () => RunAsync(() => Addresses.ExtendAsync(item.Address, ToTerm(term.Days))), "clock"))];

    private Task AddAsync() => RunAsync(async () =>
    {
        if (await Addresses.AddAsync(purpose, ToTerm(days)))
        {
            purpose = "";
        }
    });

    private async Task DeleteAsync(TemporaryMailAddress item)
    {
        if (await Shell.ConfirmAsync(Text.Format("TemporaryAddresses.question", item.Address), Text["TemporaryAddresses.questionHint"], Text["Delete"]))
        {
            await RunAsync(() => Addresses.DeleteAsync(item.Address));
        }
    }

    private async Task CopyAsync(string address)
    {
        await using var module = new ScriptModule(Script, "./Components/Mail/RecipientField.razor.js");
        copied = await module.RunAsync("copy", address) ? address : null;
    }

    private async Task RunAsync(Func<Task> work)
    {
        isBusy = true;
        await work();
        isBusy = false;
        Refresh();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
