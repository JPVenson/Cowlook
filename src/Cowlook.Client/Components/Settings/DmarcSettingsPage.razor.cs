using System.Globalization;
using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

/// <summary>Who sends mail in the name of the domain, and what to do about it (specs/ui-04, section 12.6d).</summary>
public sealed partial class DmarcSettingsPage : IDisposable
{
    private const int FewSources = 10;
    private static readonly string[] Choices = ["keep", "markRead", "trash"];
    private static readonly int[] Periods = [7, 30, 90, 365];

    /// <summary>The server looks as soon as it is asked to. Nobody should have to guess when it has finished.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    private readonly CancellationTokenSource closing = new();
    private Guid account;
    private int days = 30;
    private string address = "", afterReading = "keep";
    private bool isBusy, isChanging, showsAll;

    /// <summary>What somebody has pressed is gone when the page turns. Without another place for the focus, Esc would not reach the dialog any more.</summary>
    private bool movesFocus;
    private ElementReference field, change;
    private string? copied;

    [Inject] private IDmarcService Dmarc { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose()
    {
        Dmarc.Changed -= Refresh;
        closing.Cancel();
        closing.Dispose();
    }

    protected override Task OnInitializedAsync()
    {
        Dmarc.Changed += Refresh;
        return ShowAsync(Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (movesFocus && Dmarc is { IsLoading: false, Current: { } overview })
        {
            movesFocus = false;
            await (overview.Setup is null || isChanging ? field : change).FocusAsync();
        }
    }

    private static string BarOf(DmarcWarning warning) => warning.Level switch { "problem" => "cl-bar-error", "warning" => "cl-bar-warning", _ => "" };

    private static string IconOf(DmarcWarning warning) => warning.Level switch { "problem" => "junk", "warning" => "important", _ => "bulb" };

    private string Describe(DmarcWarning warning, string part) => Text.Format($"Dmarc.warn.{warning.Code}{part}", warning.Subject, Number(warning.Count), warning.Detail);

    private string Number(long value) => value.ToString("N0", Text.Culture);

    private async Task ShowAsync(Guid accountId)
    {
        (account, isChanging, showsAll) = (accountId, false, false);
        await Dmarc.LoadAsync(account, domain: null, days);
        if (Dmarc.Current is { Setup: null } overview)
        {
            (address, afterReading) = ($"dmarc@{overview.Domain}", "keep");
        }

        await FollowAsync();
    }

    private Task LookAsync(string domain, int period)
    {
        (days, showsAll) = (period, false);
        return Dmarc.LoadAsync(account, domain, period);
    }

    private void Change(DmarcSetup setup) => (address, afterReading, isChanging, movesFocus) = (setup.Address, setup.AfterReading, true, true);

    private void Leave() => (isChanging, movesFocus) = (false, true);

    private async Task SaveAsync()
    {
        isBusy = true;
        var isSaved = await Dmarc.SetUpAsync(account, new(address.Trim(), afterReading));
        (isBusy, isChanging) = (false, isChanging && !isSaved);
        if (isSaved)
        {
            (days, movesFocus) = (Dmarc.Current?.Days ?? days, true);
            StateHasChanged();
            await FollowAsync();
        }
    }

    private async Task EndAsync()
    {
        if (await Shell.ConfirmAsync(Text["Dmarc.question"], Text["Dmarc.questionHint"], Text["Dmarc.end"]))
        {
            isBusy = true;
            await Dmarc.EndAsync(account);
            isBusy = false;
            await ShowAsync(account);
            movesFocus = true;
        }
    }

    /// <summary>Asks again until the server has looked into the mailbox for the first time.</summary>
    private async Task FollowAsync()
    {
        var followed = account;
        while (followed == account && Dmarc.Current?.Setup is { LastRunAt: null })
        {
            await Task.Delay(Pause, Clock, closing.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (closing.IsCancellationRequested || followed != account || Dmarc.Problem is not null)
            {
                return;
            }

            await Dmarc.LoadAsync(account, domain: null, days);
        }
    }

    private async Task CopyAsync(string text)
    {
        await using var module = new ScriptModule(Script, "./Components/Mail/RecipientField.razor.js");
        copied = await module.RunAsync("copy", text) ? text : null;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
