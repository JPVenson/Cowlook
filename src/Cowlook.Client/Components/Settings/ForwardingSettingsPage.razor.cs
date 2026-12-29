using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class ForwardingSettingsPage : IDisposable
{
    private bool isOn;
    private IReadOnlyList<string> addresses = [];
    private bool keepsCopy = true;
    private string? shownEtag;
    private FilterFailure? failure;
    private bool hasConflict;
    private bool isSaved;
    private IReadOnlyList<string> outside = [];

    [Inject] private IFilterService Filters { get; set; } = default!;

    [Inject] private IAccountService Accounts { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    public void Dispose()
    {
        Guard.IsDirty = false;
        Filters.Changed -= Refresh;
    }

    protected override async Task OnInitializedAsync()
    {
        Filters.Changed += Refresh;
        await Filters.LoadAsync();
        Reset();
    }

    /// <summary>Follows a change from elsewhere as long as nobody has typed anything.</summary>
    private void Refresh() => _ = InvokeAsync(() =>
    {
        if (!Guard.IsDirty && !Filters.IsSaving && Filters.Forwarding is { } forwarding && forwarding.Etag != shownEtag)
        {
            Take(forwarding);
        }

        StateHasChanged();
    });

    private void Reset()
    {
        (failure, hasConflict, outside, Guard.IsDirty) = (null, false, [], false);
        if (Filters.Forwarding is { } forwarding)
        {
            Take(forwarding);
        }
    }

    private void Take(ForwardingDocument forwarding) =>
        (shownEtag, isOn, addresses, keepsCopy) = (forwarding.Etag, forwarding.Enabled, forwarding.Addresses, forwarding.KeepCopy);

    private void Touch() => (Guard.IsDirty, isSaved, outside) = (true, false, []);

    /// <summary>Asks once before mail leaves the house for somebody new.</summary>
    private Task SaveAsync()
    {
        var before = Filters.Forwarding is { Enabled: true } current ? current.Addresses : [];
        outside = isOn ? RuleErrors.Outside(addresses.Except(before, StringComparer.OrdinalIgnoreCase), Accounts.Find(Filters.AccountId)?.Address ?? "") : [];
        return outside.Count > 0 ? Task.CompletedTask : WriteAsync();
    }

    private async Task WriteAsync(bool overwrites = false)
    {
        // The document behind the form follows changes of others, so the server would not notice this.
        (failure, hasConflict, outside) = (null, !overwrites && Filters.Forwarding?.Etag != shownEtag, []);
        if (hasConflict)
        {
            return;
        }

        isSaved = await Filters.SaveForwardingAsync(new(isOn, addresses, keepsCopy), overwrites);
        if (isSaved)
        {
            Reset();
            return;
        }

        failure = Filters.Failure;
        hasConflict = failure?.Code == ProblemCodes.StateMismatch;
        if (hasConflict || failure?.Errors.Count > 0)
        {
            Filters.ForgetFailure();
        }
    }
}
