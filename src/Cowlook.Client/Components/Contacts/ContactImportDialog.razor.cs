using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Contacts;

/// <summary>Takes the contacts of files into an address book. Sending the same file once more makes nobody twice.</summary>
public sealed partial class ContactImportDialog : IDisposable
{
    private ElementReference dialog, confirm;
    private IReadOnlyList<LocalFile> files = [];
    private Guid target;
    private ImportProgress? progress;
    private ImportOutcome? outcome;
    private bool isBusy, isGone, focusesConfirm;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The address book the files were dropped on.</summary>
    [Parameter] public Guid? Into { get; set; }

    /// <summary>The file, if it is known already.</summary>
    [Parameter] public LocalFile? Given { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private IReadOnlyList<AddressBookSummary> Books => [.. Contacts.Books.Where(book => book.CanWrite)];

    private bool IsDone => outcome is { Result: not null, Problem: null };

    public void Dispose() => isGone = true;

    protected override void OnInitialized()
    {
        target = Into ?? Contacts.TargetBook?.Id ?? default;
        if (Given is { } file)
        {
            Take([file]);
        }
    }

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
        var result = await Contacts.ImportAsync(target, files, now =>
        {
            progress = now;
            StateHasChanged();
        });
        if (!isGone)
        {
            (isBusy, outcome) = (false, result);
        }
    }

    private string Explain(string code) => code switch
    {
        ProblemCodes.NoContacts => Text["Person.Import.noFile"],
        ProblemCodes.LimitExceeded or ProblemCodes.PayloadTooLarge => Text["Person.Import.tooMuch"],
        _ => Text.ContactProblem(code)
    };

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" && !isBusy ? Closed.InvokeAsync() : Task.CompletedTask;
}
