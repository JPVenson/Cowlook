using System.Text;
using System.Text.Json;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Settings;

/// <summary>Shows what somebody has in SOGo and what becomes of it here, and takes it over if they want that.</summary>
public sealed partial class SogoImportDialog : IDisposable
{
    private const int LongestText = 200;
    private const string Inbox = "INBOX/";

    private readonly HashSet<string> wanted = new(StringComparer.OrdinalIgnoreCase);
    private ElementReference dialog, confirm, close;
    private SogoImport? found;
    private SogoImportResult? result;
    private JsonElement? settings;
    private string? problem, detail;
    private string pasted = "";
    private bool isBusy, isGone, takesFilters = true, movesFocus;

    [Inject] private ISogoImportService Imports { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public Guid AccountId { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>A folder that is made only then has no name yet but its path.</summary>
    private RuleText SentencesFor(RuleEntry rule) => new(Text, id => Mail.Folders.FirstOrDefault(folder => folder.Id == id) is { } folder ? Text.FolderName(folder, Mail.Folders)
        : rule.Actions.FirstOrDefault(action => action.FolderId == id)?.FolderPath is not { } path ? null : path.StartsWith(Inbox, StringComparison.Ordinal) ? path[Inbox.Length..] : path, keyword => Text.CategoryName(keyword, Categories.Items));

    private bool CanConfirm => !isBusy && (CanTakeFilters || wanted.Count != 0);

    private bool CanTakeFilters => takesFilters && found is { HasFilters: true };

    /// <summary>What filters mail in SOGo now and has no counterpart here. It ends with SOGo's script.</summary>
    private int Lost => !CanTakeFilters ? 0 : found!.Filters.Count(filter => filter is { Enabled: true, Obstacle: not null }) + (found.Forwarding?.Obstacle is null or "own" ? 0 : 1);

    public void Dispose() => isGone = true;

    protected override Task OnInitializedAsync() => LookAsync(null);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await dialog.FocusAsync();
        }
        else if (movesFocus)
        {
            // The button that had it is gone or was switched off. Without the focus Escape would not get here.
            movesFocus = false;
            await (result is not null ? close : found is not null && CanConfirm ? confirm : dialog).FocusAsync();
        }
    }

    private async Task LookAsync(JsonElement? given)
    {
        (isBusy, problem, detail) = (true, null, null);
        var (now, failure) = await Imports.LookAsync(AccountId, given);
        if (isGone)
        {
            return;
        }

        (isBusy, problem) = (false, failure);
        if (now is not null)
        {
            (found, settings) = (now, given);
            wanted.Clear();
            wanted.UnionWith(now.Signatures.Where(signature => !signature.IsKnown).Select(signature => signature.Address));
            movesFocus |= given is not null;
        }
    }

    private async Task TakeFileAsync(IReadOnlyList<LocalFile> chosen)
    {
        if (chosen is [var file, ..] && file.Size <= SogoImportPreviewRequest.MaxBytes * 2L && await file.ReadAsync(CancellationToken.None) is { } bytes)
        {
            await UseAsync(Encoding.UTF8.GetString(bytes));
        }
        else if (chosen.Count != 0)
        {
            problem = ProblemCodes.PayloadTooLarge;
        }
    }

    private async Task UseAsync(string text)
    {
        // The passwords in it must not stay on the screen.
        pasted = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (SogoFile.Read(text) is not { } read)
        {
            problem = ProblemCodes.BadRequest;
            return;
        }

        await LookAsync(read);
    }

    private async Task TakeAsync()
    {
        (isBusy, problem, detail) = (true, null, null);
        (var done, var failure, detail) = await Imports.TakeAsync(AccountId, found!, settings, CanTakeFilters, [.. wanted]);
        if (isGone)
        {
            return;
        }

        if (failure == ProblemCodes.StateMismatch)
        {
            // Something has changed in between. What is shown has to be what happens.
            await LookAsync(settings);
            (problem, movesFocus) = (problem ?? failure, true);
            return;
        }

        (isBusy, problem, result, movesFocus) = (false, failure, done, true);
    }

    private void Choose(string address, bool isOn) => _ = isOn ? wanted.Add(address) : wanted.Remove(address);

    private IEnumerable<string> Lines(SogoImportResult done)
    {
        if (done.Rules != 0)
        {
            yield return done.Rules == 1 ? Text["Sogo.done.rule"] : Text.Format("Sogo.done.rules", done.Rules);
        }

        if (done.HasAutomaticReply)
        {
            yield return Text["Sogo.done.reply"];
        }

        if (done.HasForwarding)
        {
            yield return Text["Sogo.done.forwarding"];
        }

        if (done.Signatures != 0)
        {
            yield return done.Signatures == 1 ? Text["Sogo.done.signature"] : Text.Format("Sogo.done.signatures", done.Signatures);
        }

        if (CanTakeFilters)
        {
            yield return Text["Sogo.done.switched"];
        }
    }

    private static string Shorten(string text) => text.Length <= LongestText ? text : $"{text[..LongestText]}…";

    private string Explain(string code) => code switch
    {
        ProblemCodes.BadRequest => Text["Sogo.noSettings"],
        ProblemCodes.PayloadTooLarge => Text["Sogo.tooLarge"],
        ProblemCodes.StateMismatch => Text["Sogo.changed"],
        ProblemCodes.ProviderRefused => Text["Sogo.refused"],
        _ => RuleErrors.Describe(Text, new(code, null, [], null, null))
    };

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" && !(isBusy && found is not null) ? Closed.InvokeAsync() : Task.CompletedTask;
}
