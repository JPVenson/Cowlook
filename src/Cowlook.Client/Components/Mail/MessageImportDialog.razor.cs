using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>Puts the messages of files into a folder. Sending the same file once more makes nothing twice.</summary>
public sealed partial class MessageImportDialog : IDisposable
{
    private ElementReference dialog, confirm;
    private IReadOnlyList<LocalFile> files = [];
    private ImportProgress? progress;
    private ImportOutcome? outcome;
    private bool isBusy, isGone, focusesConfirm;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public Guid Into { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private bool IsDone => outcome is { Result: not null, Problem: null };

    public void Dispose() => isGone = true;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesConfirm)
        {
            focusesConfirm = false;
            await confirm.FocusAsync();
        }
        else if (firstRender)
        {
            await dialog.FocusAsync();
        }
    }

    private void Take(IReadOnlyList<LocalFile> chosen) => (files, progress, outcome, focusesConfirm) = (chosen, null, null, chosen.Count > 0);

    private async Task ImportAsync()
    {
        (isBusy, progress, outcome) = (true, null, null);
        var result = await Mail.ImportAsync(Into, files, now =>
        {
            progress = now;
            StateHasChanged();
        });
        if (!isGone)
        {
            (isBusy, outcome) = (false, result);
        }
    }

    private string Explain(string code) => Text[code switch
    {
        ProblemCodes.NoMessages => "Import.mail.none",
        ProblemCodes.LimitExceeded or ProblemCodes.PayloadTooLarge => "Import.mail.tooMuch",
        _ => "UpdateError"
    }];

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" && !isBusy ? Closed.InvokeAsync() : Task.CompletedTask;
}
