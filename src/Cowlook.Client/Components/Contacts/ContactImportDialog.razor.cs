using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Contacts;

/// <summary>Takes the contacts of a file into an address book. Sending the same file once more makes nobody twice.</summary>
public sealed partial class ContactImportDialog : IDisposable
{
    /// <summary>As much as the server takes.</summary>
    private const long MaxFileBytes = 10 * 1024 * 1024;

    private ElementReference dialog;
    private IBrowserFile? file;
    private Guid target;
    private ImportResponse? result;
    private string? problem;
    private bool isBusy, isGone;

    [Inject] private IContactService Contacts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    private IReadOnlyList<AddressBookSummary> Books => [.. Contacts.Books.Where(book => book.CanWrite)];

    private bool IsDone => result is { Next: null } && problem is null && !isBusy;

    public void Dispose() => isGone = true;

    protected override void OnInitialized() => target = Contacts.TargetBook?.Id ?? default;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await dialog.FocusAsync();
        }
    }

    private void TakeFile(InputFileChangeEventArgs args) => (file, result, problem) = (args.File, null, null);

    private async Task ImportAsync()
    {
        (isBusy, result, problem) = (true, null, null);
        string? code;
        try
        {
            using var content = new MemoryStream();
            await using var stream = file!.OpenReadStream(MaxFileBytes);
            await stream.CopyToAsync(content);
            (result, code) = await Contacts.ImportAsync(target, content.ToArray(), part =>
            {
                result = part;
                StateHasChanged();
            });
        }
        catch (IOException)
        {
            // Too large, or it cannot be read any more.
            code = file!.Size > MaxFileBytes ? ProblemCodes.LimitExceeded : ProblemCodes.NoContacts;
        }

        if (!isGone)
        {
            (isBusy, problem) = (false, code is null ? null : result is not null ? Text["Person.Import.stopped"] : code switch
            {
                ProblemCodes.NoContacts => Text["Person.Import.noFile"],
                ProblemCodes.LimitExceeded or ProblemCodes.PayloadTooLarge => Text["Person.Import.tooMuch"],
                _ => Text.ContactProblem(code)
            });
        }
    }

    private string Describe(ImportResponse done) => done.Next is { } next ? Text.Format("Person.Import.progress", Text.Number(next), Text.Number(done.Total))
        : string.Join(' ', new (string Key, int Count)[] { ("created", done.Created), ("existing", done.Existing), ("failed", done.Failed) }
            .Where(part => part.Count > 0).Select(part => part.Count == 1 ? Text[$"Person.Import.{part.Key}.1"] : Text.Format($"Person.Import.{part.Key}", Text.Number(part.Count))));

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" && !isBusy ? Closed.InvokeAsync() : Task.CompletedTask;
}
