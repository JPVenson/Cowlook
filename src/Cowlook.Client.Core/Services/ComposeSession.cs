using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>One message somebody is writing in this window. Components change it through <see cref="IComposeService"/>.</summary>
public sealed class ComposeSession
{
    private readonly List<UploadItem> _uploads = [];

    internal ComposeSession(Draft draft) => Load(draft);

    public Guid Id => Draft.Id;
    public string Mode => Draft.Mode;
    public Guid? SourceMessageId => Draft.SourceMessageId;

    /// <summary>What the person can change, as it stands on the screen.</summary>
    public DraftContent Content { get; internal set; } = null!;
    public MailAddress From => Content.From;

    /// <summary>The mailbox the message leaves from. The draft follows when it is saved.</summary>
    public Guid AccountId => Content.AccountId ?? Draft.AccountId;
    public IReadOnlyList<MailAddress> To => Content.To;
    public IReadOnlyList<MailAddress> Cc => Content.Cc;
    public IReadOnlyList<MailAddress> Bcc => Content.Bcc;
    public string Subject => Content.Subject;
    public string Html => Content.Html;
    public string Importance => Content.Importance;
    public bool IsPlainText => Content.IsPlainText;

    /// <summary>The recipients are asked to say when they have opened it.</summary>
    public bool RequestsReceipt => Content.RequestsReceipt;
    /// <summary>Where answers go, if that was chosen for this message.</summary>
    public IReadOnlyList<MailAddress> ReplyTo => Content.ReplyTo ?? [];
    public bool Signs => Content.Signs;
    public bool Encrypts => Content.Encrypts;

    /// <summary>The message carries another time for a meeting.</summary>
    public bool HasProposal => Draft.HasProposal;
    public IReadOnlyList<DraftAttachment> Attachments { get; internal set; } = [];
    public IReadOnlyList<UploadItem> Uploads => _uploads;

    public SaveState State { get; internal set; }
    public DateTimeOffset? SavedAt { get; internal set; }

    public SenderState SenderState { get; internal set; }

    /// <summary>Why the sender is what it is: a resource key for the line below the field, or null.</summary>
    public string? SenderNote { get; internal set; }

    /// <summary>What the mail server said about the sender.</summary>
    public string? SenderDetail { get; internal set; }

    /// <summary>The address a note is about, if it is not the sender.</summary>
    public string? NotedAddress { get; internal set; }

    public bool IsSending { get; internal set; }

    /// <summary>Why the last attempt to send or to save did not work, a code of <see cref="ProblemCodes"/>, or <c>offline</c>.</summary>
    public string? Problem { get; internal set; }
    public string? ProblemDetail { get; internal set; }

    /// <summary>The text is shown as HTML. Until the person is done with it, it stands there as they have written it, and nobody has cleaned it.</summary>
    public bool ShowsHtml { get; internal set; }

    /// <summary>Grows whenever the text comes from the server and not from the editor.</summary>
    public int Loads { get; private set; }

    public bool HasRecipients => To.Concat(Cc).Concat(Bcc).Any();

    /// <summary>Entries that are no addresses. They are never saved, and nothing is sent while there is one.</summary>
    public bool HasInvalidRecipients => To.Concat(Cc).Concat(Bcc).Concat(ReplyTo).Any(person => !RecipientParser.IsAddress(person.Address));

    internal Draft Draft { get; private set; } = null!;
    internal DateTimeOffset? FirstChangeAt { get; set; }
    internal Task<bool>? Saving { get; set; }
    internal CancellationTokenSource? Timer { get; set; }
    internal int Changes { get; set; }

    internal void Load(Draft draft)
    {
        Draft = draft;
        Content = draft.ToContent();
        Attachments = draft.Attachments;
        State = draft.Etag == "\"1\"" ? SaveState.Untouched : SaveState.Saved;
        SavedAt = State == SaveState.Saved ? draft.SavedAt : null;
        ShowsHtml = false;
        Loads++;
    }

    /// <summary>What is on the screen is newer than what came back, so only the version is taken over.</summary>
    internal void NoteSaved(Draft draft)
    {
        Draft = draft;
        SavedAt = draft.SavedAt;
    }

    internal void PutUpload(UploadItem item)
    {
        var index = _uploads.FindIndex(other => other.Key == item.Key);
        if (index < 0)
        {
            _uploads.Add(item);
        }
        else
        {
            _uploads[index] = item;
        }
    }

    internal UploadItem? RemoveUpload(int key)
    {
        var item = _uploads.Find(other => other.Key == key);
        _uploads.RemoveAll(other => other.Key == key);
        return item;
    }

    internal DraftContent GetValidContent() => Content with { To = Valid(To), Cc = Valid(Cc), Bcc = Valid(Bcc), ReplyTo = ReplyTo.Count == 0 ? null : Valid(ReplyTo) };

    private static IReadOnlyList<MailAddress> Valid(IReadOnlyList<MailAddress> people) => [.. people.Where(person => RecipientParser.IsAddress(person.Address))];
}
