using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Mailboxes of other servers that the person has added (specs/ui-04, section 12.3). The operator decides which servers there are.</summary>
public sealed partial class LinkedAccounts : IDisposable
{
    private string address = "", password = "", userName = "", server = "";
    private string? problem;
    private bool isBusy, wantsFocus, isDone;

    /// <summary>The account whose password is asked for, the empty id for a new one, or null.</summary>
    private Guid? form;

    /// <summary>Kept for a repetition after a lost answer, so that nothing is added twice.</summary>
    private Guid newId;
    private ElementReference first;

    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private LinkableServer? Chosen => Accounts.Servers.FirstOrDefault(choice => choice.Id == server) ?? (Accounts.Servers is [var only] ? only : null);

    private IReadOnlyList<AccountSummary> Linked => [.. Accounts.Accounts.Where(account => !account.IsPrimary)];

    public void Dispose() => Accounts.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Accounts.Changed += Refresh;

        if (Accounts.LinkResult is { } result)
        {
            // Said once. The browser was away meanwhile, and this is where it had left.
            (Accounts.LinkResult, isDone, problem) = (null, result == AccountLinkResults.Done, result == AccountLinkResults.Done ? null : result);
        }
        else if (Linked.FirstOrDefault(account => account.Connection is { State: "attentionRequired", Action: not "redirect" }) is { } waiting)
        {
            // Whoever comes here because an account needs a password finds the field at once.
            Open(waiting);
        }

        return Accounts.LoadServersAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (wantsFocus && form is not null)
        {
            wantsFocus = false;
            await first.FocusAsync();
        }
    }

    private void Open(AccountSummary? account)
    {
        Close();
        (form, newId, wantsFocus) = (account?.Id ?? Guid.Empty, Guid.CreateVersion7(), true);
        server = Accounts.Servers is [var only, ..] ? only.Id : "";
    }

    private void Close() => (form, address, password, userName, problem, isDone) = (null, "", "", "", null, false);

    private bool IsRedirect(AccountSummary account) => account.Connection.Action == "redirect" || Accounts.Servers.Any(choice => choice.Id == account.BackendId && choice.SignIn == "redirect");

    private Task AddAsync() => RunAsync(() => Accounts.LinkAsync(new(newId, server, address.Trim(), password, userName.Trim() is { Length: > 0 } name ? name : null)));

    private Task SetPasswordAsync(AccountSummary account) => RunAsync(() => Accounts.SetPasswordAsync(account.Id, password));

    private async Task RemoveAsync(AccountSummary account)
    {
        if (await Shell.ConfirmAsync(Text.Format("Accounts.remove.question", account.Address), Text["Accounts.remove.hint"], Text["Remove"]))
        {
            Close();
            await RunAsync(() => Accounts.UnlinkAsync(account.Id));
        }
    }

    private async Task RunAsync(Func<Task<string?>> work)
    {
        (isBusy, problem) = (true, null);
        problem = await work();
        isBusy = false;
        if (problem is null)
        {
            Close();
        }
    }

    private string StateOf(AccountSummary account) => account.Connection switch
    {
        { State: "attentionRequired", Action: "redirect" } => Text["Accounts.state.redirect"],
        { State: "attentionRequired" } => Text["Accounts.state.password"],
        { State: "unavailable", Action: "contactAdministrator" } => Text["Accounts.state.gone"],
        { State: "unavailable" } => Text["Accounts.state.unavailable"],
        _ => account.ServerName ?? ""
    };

    private string Explain(string code) => Text[code switch
    {
        ProblemCodes.CredentialsRefused => "Accounts.problem.password",
        ProblemCodes.AlreadyExists => "Accounts.problem.known",
        ProblemCodes.ProviderUnreachable => "Accounts.problem.unreachable",
        ProblemCodes.SenderNotGranted => "Accounts.problem.address",
        ProblemCodes.LimitExceeded => "Accounts.problem.many",
        ProblemCodes.RateLimited => "Accounts.problem.wait",
        AccountLinkResults.StateInvalid => "Accounts.problem.state",
        AccountLinkResults.ConsentMissing => "Accounts.problem.consent",
        AccountLinkResults.MailboxClosed => "Accounts.problem.closed",
        AccountLinkResults.OtherAccount => "Accounts.problem.other",
        ProblemCodes.BadRequest or ProblemCodes.ValidationFailed => "Accounts.problem.invalid",
        _ => "UpdateError"
    }];

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
