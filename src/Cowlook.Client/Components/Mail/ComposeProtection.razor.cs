using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>Says while somebody writes whether the message can be signed and encrypted, and what is missing (specs/ui-03, section 10.5).</summary>
public sealed partial class ComposeProtection : IDisposable
{
    /// <summary>The same number as on the server. Each of them gets a message of their own.</summary>
    private const int MaxHidden = 20;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(300);
    private KeyCheck? check;
    private string? asked;
    private ProtectionState reported = new();
    private bool isStale;
    private bool isLooking;
    private bool hasLooked;
    private CancellationTokenSource? waiting;

    [Inject] private IKeyService Keys { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ComposeSession Session { get; set; } = default!;

    [Parameter] public EventCallback<ProtectionState> Changed { get; set; }

    /// <summary>The same choice as on the server: the first kind that can do what is asked for, otherwise the one that comes closest.</summary>
    private KeyCheckKind? Choice => check is not { Kinds: { Count: > 0 } kinds } ? null : kinds.FirstOrDefault(IsEnough) ?? kinds[0];

    private string? Hint => Session.Encrypts && Session.Bcc.Count > MaxHidden ? "Seal.hidden"
        : check is null || (check.Kinds.Any(IsEnough)) ? null
        : Choice is null || (Session.Encrypts ? !Choice.CanEncrypt : Choice.SigningKeyId is null) ? "Seal.noOwn"
        : Choice.Missing.Count > 0 ? "Seal.missing" : "Seal.noOwn";

    private string MissingNames => Hint == "Seal.missing" ? string.Join(", ", Choice!.Missing) : Session.From.Address;

    private IReadOnlyList<string> Recipients => Session.Encrypts ? [.. Session.To.Concat(Session.Cc).Concat(Session.Bcc).Select(person => person.Address).Where(RecipientParser.IsAddress)] : [];

    public void Dispose()
    {
        Keys.Changed -= Forget;
        waiting?.Cancel();
        waiting?.Dispose();
    }

    protected override void OnInitialized() => Keys.Changed += Forget;

    protected override async Task OnParametersSetAsync()
    {
        // The form is drawn with every letter. Only another sender, other recipients or other keys make a difference.
        var question = Session.Encrypts || Session.Signs ? $"{Session.From.Address}|{Session.Signs}|{Session.Encrypts}|{string.Join('|', Recipients)}" : null;
        if (question == asked && !isStale)
        {
            await ReportAsync();
            return;
        }

        (asked, isStale, hasLooked) = (question, false, hasLooked && question == asked);
        waiting?.Cancel();
        waiting?.Dispose();
        waiting = new();
        var token = waiting.Token;
        if (question is null)
        {
            check = null;
            await ReportAsync();
            return;
        }

        await Task.Delay(Pause, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!token.IsCancellationRequested && await Keys.CheckAsync(Session.From.Address, Recipients) is { } answer && !token.IsCancellationRequested)
        {
            check = answer;
            await ReportAsync();
        }
    }

    /// <summary>Only what is new: the form is drawn after every report, and that brings it here again.</summary>
    private Task ReportAsync()
    {
        var state = new ProtectionState(Hint, Session.Signs && Choice is { IsUnlocked: false } choice ? choice.SigningKeyId : null);
        if (reported == state)
        {
            return Task.CompletedTask;
        }

        reported = state;
        return Changed.InvokeAsync(state);
    }

    private bool IsEnough(KeyCheckKind kind) => (!Session.Signs || kind.SigningKeyId is not null) && (!Session.Encrypts || (kind.CanEncrypt && kind.Missing.Count == 0));

    private async Task LookUpAsync()
    {
        isLooking = true;
        foreach (var address in Choice?.Missing ?? [])
        {
            await Keys.LookUpAsync(address);
        }

        (isLooking, hasLooked) = (false, true);
    }

    /// <summary>The keys have changed, so the answer may be another one.</summary>
    private void Forget() => _ = InvokeAsync(async () =>
    {
        isStale = true;
        await OnParametersSetAsync();
        StateHasChanged();
    });
}
