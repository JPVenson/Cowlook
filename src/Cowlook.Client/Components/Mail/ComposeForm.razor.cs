using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Pages;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>The form of one message (specs/ui-03, section 4). Everything typed here is with the server a few seconds later.</summary>
public sealed partial class ComposeForm : IAsyncDisposable
{
    private SenderField? sender;
    private RecipientField? to, cc, bcc, replyTo;
    private Editor? editor;
    private ElementReference host;
    private string? picksFor;
    private bool showsReplyTo, showsCc, showsBcc, hasInvalid, picksTime, namesTemplate, isBlocked;
    private ScriptModule? module;
    private IReadOnlyList<string> refusals = [];

    /// <summary>The sender is another one, and the signature of the old one stays because somebody has changed it.</summary>
    private bool keepsSignature;
    private Question? question;
    private ProtectionState protection = new();
    private string? passphraseError;

    /// <summary>The passphrase is asked for, and then the message leaves at this time.</summary>
    private (Guid Key, DateTimeOffset? At)? waitsForKey;

    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IKeyService Keys { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ComposeSession Session { get; set; } = default!;

    /// <summary>Above the message that is answered, instead of filling the pane.</summary>
    [Parameter] public bool IsInline { get; set; }

    /// <summary>The form has a window of the browser for itself.</summary>
    [Parameter] public bool IsWindow { get; set; }

    /// <summary>Raised when the form has closed, so that the page can put the focus somewhere.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    private string TitleKey => Session.Mode switch { "reply" => "Reply", "replyAll" => "ReplyAll", "forward" => "Forward", _ => "New" };

    private bool ShowsCc => showsCc || Session.Cc.Count > 0;

    private bool ShowsBcc => showsBcc || Settings.AlwaysShowBcc || Session.Bcc.Count > 0;

    private IReadOnlyList<DraftAttachment> Files => [.. Session.Attachments.Where(attachment => !attachment.IsInline)];

    private bool CanSend => SendHint is null && !Session.IsSending;

    /// <summary>Why nothing can be sent right now: a resource key, or null.</summary>
    private string? SendHint => Session.State == SaveState.Gone ? "DraftGone"
        : Session.SenderState == SenderState.Denied ? "SenderCannotSend"
        : !Session.HasRecipients ? "NoRecipientsYet"
        : Session.Uploads.Any(upload => upload.Problem is null) ? "UploadsRunning"
        : (Session.Encrypts || Session.Signs) && protection.Hint is not null ? "Seal.cannotSend" : null;

    /// <summary>The key this message waits for. The server has the last word: a key can be locked meanwhile.</summary>
    private Guid? LockedKey => waitsForKey?.Key ?? (Session.Problem == ProblemCodes.KeyLocked && Guid.TryParse(Session.ProblemDetail, out var key) ? key : null);

    /// <summary>The switches are there for whoever has a key, and wherever one of them is on.</summary>
    private bool CanProtect => Session.Signs || Session.Encrypts || Keys.Items.Any(key => key.IsOwn);

    private string SaveText => Session.State switch
    {
        SaveState.Failed => Text["NotSaved"],
        SaveState.Conflict => Text["NotSavedConflict"],
        _ when Session.IsSending => Text["Sending"],
        _ when Session.SavedAt is { } savedAt => string.Format(Text.Culture, Text["SavedAt"], savedAt.ToLocalTime().ToString("t", Text.Culture)),
        _ => ""
    };

    private IReadOnlyList<MenuItem> LaterItems =>
    [
        .. LaterTimes.Create(Clock.GetLocalNow(), includesHours: false).Select(entry => new MenuItem($"compose.sendLater.{entry.Label}",
            $"{Text[entry.Label]} ({entry.Time.ToString("ddd t", Text.Culture)})", () => SendAsync(entry.Time), "clock")),
        new("compose.sendLater.custom", Text["CustomTime"], PickTimeAsync, "calendar", StartsGroup: true)
    ];

    private IReadOnlyList<MenuItem> MoreItems =>
    [
        new("compose.saveDraft", Text["SaveDraft"], async () => await SaveAsync(), "drafts"),
        new("compose.plainText", Text["PlainText"], TogglePlainTextAsync, IsChecked: Session.IsPlainText, StartsGroup: true),
        new("compose.importance.high", Text["ImportanceHigh"], () => SetImportance("high"), IsChecked: Session.Importance == "high", StartsGroup: true),
        new("compose.importance.normal", Text["ImportanceNormal"], () => SetImportance("normal"), IsChecked: Session.Importance == "normal"),
        new("compose.importance.low", Text["ImportanceLow"], () => SetImportance("low"), IsChecked: Session.Importance == "low"),
        new("compose.replyTo", Text["SetReplyTo"], ToggleReplyToAsync, IsChecked: showsReplyTo || Session.ReplyTo.Count > 0, StartsGroup: true),
        new("compose.receipt", Text["RequestReceipt"], ToggleReceipt, IsChecked: Session.RequestsReceipt)
    ];

    private IReadOnlyList<MenuItem> SignatureItems =>
    [
        .. Signatures.Select(signature => new MenuItem("compose.signature.use", signature.Name, () => UseSignatureAsync(signature.Html), "signature")),
        new("compose.signature.none", Text["NoSignature"], () => UseSignatureAsync(null), StartsGroup: Signatures.Count > 0)
    ];

    private IReadOnlyList<Signature> Signatures => [.. Senders.Options.Signatures.Where(signature => !signature.IsTemplate)];

    private IReadOnlyList<MenuItem> TemplateItems =>
    [
        .. Senders.Options.Signatures.Where(template => template.IsTemplate).Select(template => new MenuItem("compose.template.use", template.Name, () => editor!.InsertAsync(template.Html), "drafts")),
        new("compose.template.save", Text["SaveAsTemplate"], AskForTemplateNameAsync, StartsGroup: true),
        new("compose.template.manage", Text["ManageTemplates"], ManageTemplates, "settings")
    ];

    public async ValueTask DisposeAsync()
    {
        Compose.Changed -= Refresh;
        Senders.Changed -= Refresh;
        Keys.Changed -= Refresh;
        await (module?.DisposeAsync() ?? ValueTask.CompletedTask);
    }

    protected override void OnInitialized()
    {
        Compose.Changed += Refresh;
        Senders.Changed += Refresh;
        Keys.Changed += Refresh;
        if (!Keys.IsLoaded)
        {
            _ = Keys.LoadAsync();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // Decided before the editor has loaded, because somebody may enter the recipients meanwhile.
            var beginsInText = Session.HasRecipients || Session.Mode is "reply" or "replyAll";
            if (!beginsInText)
            {
                await to!.FocusAsync();
            }

            await editor!.WatchAsync(host);
            if (beginsInText)
            {
                await editor.BeginAsync();
            }
        }

        await editor!.GuardAsync(Session.State is SaveState.Changed or SaveState.Saving or SaveState.Failed or SaveState.Conflict || Session.IsSending || Session.Uploads.Count > 0);
    }

    private Task ManageTemplates()
    {
        Shell.OpenSettings("templates");
        return Task.CompletedTask;
    }

    private Task RunAsync(string command) => command switch
    {
        "send" => CanSend ? SendAsync() : Task.CompletedTask,
        "save" => SaveAsync(),
        "close" => CloseAsync(),
        _ => Task.CompletedTask
    };

    /// <summary>Takes over everything that is still being typed, wherever that is.</summary>
    private async Task CommitAsync()
    {
        await (sender?.CommitAsync() ?? Task.CompletedTask);
        foreach (var field in new[] { to, cc, bcc, replyTo })
        {
            await (field?.CommitAsync() ?? Task.CompletedTask);
        }

        var html = await editor!.ReadAsync();
        if (html != Session.Html)
        {
            Compose.Edit(Session, content => content with { Html = html });
        }
    }

    private async Task<bool> SaveAsync()
    {
        await CommitAsync();
        return await Compose.SaveAsync(Session);
    }

    private async Task CloseAsync()
    {
        await CommitAsync();
        if (await Compose.CloseAsync(Session))
        {
            await Closed.InvokeAsync();
        }
    }

    private async Task MoveToWindowAsync()
    {
        // The window comes first: a browser opens one only right after a click, and saving can take longer.
        module ??= new(Script, "./Components/Mail/ComposeForm.razor.js");
        isBlocked = !await module.GetAsync("reserve", false);
        if (isBlocked)
        {
            return;
        }

        await CommitAsync();
        hasInvalid = Session.HasInvalidRecipients;
        if (hasInvalid || !await Compose.SaveAsync(Session))
        {
            await module.RunAsync("abandon");
            return;
        }

        await module.RunAsync("lead", $"{Navigation.BaseUri}{ComposePage.AddressOf(Session.Id)}");
        Compose.HandOver(Session);
        await Closed.InvokeAsync();
    }

    private async Task SendAsync(DateTimeOffset? at = null, bool isAsked = false, bool isUnlocked = false)
    {
        await CommitAsync();
        hasInvalid = Session.HasInvalidRecipients;
        if (hasInvalid || !CanSend)
        {
            StateHasChanged();
            return;
        }

        if (!isAsked)
        {
            var forgot = Settings.RemindOfAttachments && Files.Count == 0 && MentionsAttachment().IsMatch(await editor!.ReadOwnTextAsync());
            if (forgot || string.IsNullOrWhiteSpace(Session.Subject))
            {
                question = new(Text[forgot ? "ForgottenAttachment" : "NoSubjectQuestion"], forgot ? Text["ForgottenAttachmentHint"] : null, Text["SendAnyway"], () => SendAsync(at, isAsked: true));
                return;
            }
        }

        passphraseError = null;
        if (Session.Signs && protection.LockedKey is { } locked && !isUnlocked)
        {
            waitsForKey = (locked, at);
            return;
        }

        if (await Compose.SendAsync(Session, at))
        {
            await Closed.InvokeAsync();
        }
        else if (Session.Problem == ProblemCodes.KeyLocked && LockedKey is { } key)
        {
            waitsForKey = (key, at);
        }
    }

    private async Task UnlockAndSendAsync(Guid key, string passphrase)
    {
        if (!await Keys.UnlockAsync(key, passphrase))
        {
            passphraseError = Text.KeyProblem(Keys.Problem ?? "");
            return;
        }

        var at = waitsForKey?.At;
        ForgetPassphrase();
        await SendAsync(at, isAsked: true, isUnlocked: true);
    }

    private void ForgetPassphrase()
    {
        (waitsForKey, passphraseError) = (null, null);
        Compose.ForgetProblem(Session);
    }

    /// <summary>Whoever is named in the text gets the message.</summary>
    private void AddMentioned(IReadOnlyList<MailAddress> people)
    {
        var missing = people.Where(person => !Session.To.Concat(Session.Cc).Concat(Session.Bcc).Any(other => other.Address.Equals(person.Address, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (missing.Length > 0)
        {
            Compose.Edit(Session, content => content with { To = [.. content.To, .. missing] });
        }
    }

    private void ToggleEncryption()
    {
        if (Session.Encrypts && Session.Mode is "reply" or "replyAll" or "forward")
        {
            // It may quote what somebody has sent in confidence.
            question = new(Text["Seal.offQuestion"], Text["Seal.offHint"], Text["Seal.off"], () => SwitchEncryption(false));
            return;
        }

        SwitchEncryption(!Session.Encrypts);
    }

    private Task SwitchEncryption(bool isOn)
    {
        Compose.Edit(Session, content => content with { Encrypts = isOn });
        return Task.CompletedTask;
    }

    private Task AskForTemplateNameAsync()
    {
        namesTemplate = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task SaveTemplateAsync(string name)
    {
        namesTemplate = false;
        if (!await Senders.PutSignatureAsync(new(null, Session.AccountId, name, await editor!.ReadOwnHtmlAsync(), IsTemplate: true)))
        {
            refusals = [Senders.Problem == ProblemCodes.PayloadTooLarge ? Text.Format("TemplateTooLarge", Text.Size(SignatureRequest.MaxPictureBytes)) : Text["UpdateError"]];
        }
    }

    private Task PickTimeAsync()
    {
        picksTime = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task SendAtAsync(DateTimeOffset time)
    {
        picksTime = false;
        return SendAsync(time);
    }

    private async Task AskToDiscardAsync()
    {
        if (Session.State == SaveState.Untouched)
        {
            await Compose.CloseAsync(Session);
            await Closed.InvokeAsync();
            return;
        }

        question = new(Text["DiscardQuestion"], null, Text["Discard"], async () =>
        {
            await Compose.DiscardAsync(Session);
            await Closed.InvokeAsync();
        });
    }

    private Task AnswerAsync(Question answered)
    {
        question = null;
        return answered.Confirmed();
    }

    private async Task TogglePlainTextAsync()
    {
        if (Session.IsPlainText)
        {
            await SwitchAsync(isPlainText: false);
            return;
        }

        question = new(Text["PlainTextQuestion"], Text["PlainTextHint"], Text["PlainTextSwitch"], () => SwitchAsync(isPlainText: true));
        StateHasChanged();
    }

    private async Task SwitchAsync(bool isPlainText)
    {
        await CommitAsync();
        await Compose.SetPlainTextAsync(Session, isPlainText);
        await editor!.FocusAsync();
    }

    private void MoveRecipient((MailAddress Person, string Field) wanted)
    {
        var (person, field) = wanted;
        showsCc |= field == "cc";
        showsBcc |= field == "bcc";
        Compose.Edit(Session, content => content with { To = Place(content.To, "to"), Cc = Place(content.Cc, "cc"), Bcc = Place(content.Bcc, "bcc") });

        IReadOnlyList<MailAddress> Place(IReadOnlyList<MailAddress> people, string name) => [.. people.Where(other => other != person), .. field == name ? [person] : Array.Empty<MailAddress>()];
    }

    /// <summary>Answers go somewhere else than to the sender, for this message only.</summary>
    private Task ToggleReplyToAsync()
    {
        showsReplyTo = !showsReplyTo && Session.ReplyTo.Count == 0;
        if (!showsReplyTo)
        {
            Compose.Edit(Session, content => content with { ReplyTo = null });
        }

        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task AddPeopleAsync(string field, IReadOnlyList<MailAddress> people)
    {
        picksFor = null;
        await CommitAsync();
        var known = Session.To.Concat(Session.Cc).Concat(Session.Bcc).Select(person => person.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = people.Where(person => !known.Contains(person.Address)).ToArray();
        Compose.Edit(Session, content => field switch
        {
            "cc" => content with { Cc = [.. content.Cc, .. added] },
            "bcc" => content with { Bcc = [.. content.Bcc, .. added] },
            _ => content with { To = [.. content.To, .. added] }
        });
        StateHasChanged();
    }

    private Task ToggleReceipt()
    {
        Compose.Edit(Session, content => content with { RequestsReceipt = !content.RequestsReceipt });
        return Task.CompletedTask;
    }

    private Task SetImportance(string importance)
    {
        Compose.Edit(Session, content => content with { Importance = importance });
        return Task.CompletedTask;
    }

    /// <summary>In a text nobody can tell the signature from what the person has written, so it stays.</summary>
    private async Task FollowSenderAsync() => keepsSignature = !Session.IsPlainText && await editor!.SetSignatureAsync(FindSenderSignature(), isForced: false);

    private string? FindSenderSignature() => Senders.FindSignature(Session.From.Address, Session.AccountId, Session.Mode is not ("new" or "edit"));

    private async Task UseSignatureAsync(string? html)
    {
        keepsSignature = false;
        await editor!.SetSignatureAsync(html, isForced: true);
    }

    private Task PickAsync(bool isInline) => editor!.PickFilesAsync(isInline);

    private async Task AddFilesAsync(IReadOnlyList<PickedFile> files)
    {
        refusals = [];
        foreach (var file in files)
        {
            var room = Compose.FindRoom(Session);
            if (file.Size <= room)
            {
                await UploadAsync(file);
                continue;
            }

            refusals = [.. refusals, Text.Format("FileOverLimit", file.Name, Text.Size(file.Size), Text.Size(Compose.MaxMessageBytes!.Value), Text.Size(room))];
            await editor!.ForgetFileAsync(file.Key);
        }
    }

    private Task UploadAsync(PickedFile file) => editor!.UploadAsync(file.Key, Compose.BeginUpload(Session, new(file.Key, file.Name, file.Size, file.IsInline)));

    private void EndUpload(int key, DraftAttachment? attachment, string? problem)
    {
        Compose.EndUpload(Session, key, attachment, problem);
        if (attachment is { IsInline: true, Url: { } address })
        {
            _ = editor!.InsertPictureAsync(address, attachment.Name);
        }
    }

    private Task RemoveAttachmentAsync(DraftAttachment file)
    {
        refusals = [];
        return Compose.RemoveAttachmentAsync(Session, file);
    }

    private Task ForgetAsync(int key)
    {
        Compose.ForgetUpload(Session, key);
        return editor!.ForgetFileAsync(key);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(attach(ed|ment|ments|ing)?|enclosed|anhang|anhänge|angehängt\w*|anbei|beigefügt\w*|im anhang)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex MentionsAttachment();

    private sealed record Question(string Title, string? Message, string Confirm, Func<Task> Confirmed);
}
