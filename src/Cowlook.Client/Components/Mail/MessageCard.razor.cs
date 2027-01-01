using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>One message in the reading pane. In a conversation it can be closed to a line.</summary>
public sealed partial class MessageCard : IAsyncDisposable
{
    private const string Root = $"/{Contracts.Routes.ApiPrefix}/{Contracts.Routes.Messages}";

    private const int MaxDescription = 4000;
    private const int MaxPeople = 50;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private IFilingService Filing { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IProtectionService Protection { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private ITaskService Tasks { get; set; } = default!;
    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private IContactService Contacts { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter, EditorRequired] public MessageSummary Message { get; set; } = default!;
    [Parameter] public bool IsExpanded { get; set; }
    [Parameter] public bool CanCollapse { get; set; }
    [Parameter] public EventCallback Toggled { get; set; }
    [Parameter] public EventCallback<DraftSeed> Compose { get; set; }

    /// <summary>The message is in another folder now, and nobody expects it to stay open.</summary>
    [Parameter] public EventCallback Left { get; set; }

    /// <summary>Somebody wants a rule for messages like this one.</summary>
    [Parameter] public EventCallback<MessageSummary> CreateRule { get; set; }

    private ScriptModule? module;
    private bool showsOriginal;
    private bool? hasUnsubscribed;
    private bool hasReceiptFailed;
    private AttachmentSummary? viewed, read, people;

    /// <summary>Attached messages that are open. One can lie in another one, and closing it leads back.</summary>
    private readonly Stack<AttachmentSummary> attached = new();
    private bool showsDetails;
    private (LocalFile File, bool IsForPeople)? importing;

    private IEnumerable<Category> Labels => Message.Categories.Select(Categories.Find).OfType<Category>();

    /// <summary>What has become of a task made from this message: <c>Working</c>, <c>Done</c> or a code for why there is none.</summary>
    private string? taskState;

    private bool isReadAloud, picksFollowUp;

    /// <summary>What has become of the wish to let the sender through: <c>Done</c>, <c>Wrong</c> or <c>Failed</c>.</summary>
    private string? trustState;

    private MessageBody? Body { get; set; }
    private bool HasError { get; set; }
    private bool IsLoading { get; set; }

    /// <summary>A message for a locked key consists of technical parts, which help nobody who can open it here.</summary>
    private IReadOnlyList<AttachmentSummary> Files => Body?.Info.Protection is { Encryption: "locked" } ? [] : [.. Body?.Attachments.Where(attachment => !attachment.IsInline) ?? []];

    /// <summary>It is encrypted and could not be opened, so nobody knows whether it has a text.</summary>
    private bool IsClosed => Body?.Info.Protection is { Encryption: "locked" or "noKey" or "failed" };

    /// <summary>A receipt the person has to decide about. One to somebody else than the sender is never sent without a question.</summary>
    private ReceiptRequest? AskingReceipt => Body?.Info.Receipt is { } request && (Settings.Receipts == "ask" || hasReceiptFailed || (Settings.Receipts == "always" && !request.IsFromSender)) ? request : null;

    /// <summary>Answers to this message are thrown away.</summary>
    private bool IsIgnored => Body is { } body && Filing.IsIgnored(body.Message);

    private bool IsInJunk => Mail.Folders.FirstOrDefault(folder => folder.Id == Message.FolderId)?.Role == "junk";

    private bool IsExternal => Message.From is { } from && SenderNotices.IsExternal(from, Senders.Options);

    private IReadOnlyList<AttachmentSummary> Pictures => [.. Files.Where(file => file.IsImage)];

    private string WindowAddress => $"{Navigation.BaseUri}mail/message/{Message.Id}";

    private IReadOnlyList<MenuItem> MoreItems =>
    [
        new("mail.message.unread", Text[Message.IsUnread ? "MarkRead" : "MarkUnread"], () => Mail.ApplyToMessagesAsync([Message], new("setRead", Message.IsUnread)), "mail"),
        new("mail.message.trash", Text["DeleteMessage"], DeleteAsync, "trash"),
        new("mail.message.forwardAttached", Text["ForwardAttached"], () => Compose.InvokeAsync(new("new", AttachedMessageIds: [Message.Id])), "forward"),
        new("mail.message.asNew", Text["EditAsNew"], () => Compose.InvokeAsync(new("asNew", Message.Id)), "compose"),
        new("mail.message.task", Text["Todo.FromMail"], CreateTaskAsync, "tasks", IsDisabled: taskState == "Working"),
        new("mail.message.event", Text["Calendar.FromMail"], CreateEventAsync, "calendar"),
        new("mail.message.block", Text["BlockSender"], BlockAsync, "block", IsDisabled: Message.From is null || !Accounts.HasRules(Message.AccountId), StartsGroup: true),
        .. TrustItem,
        new("mail.message.always", $"{Text["AlwaysMove"]}…", () => LeaveAsync(FilingDialogs.AlwaysMoveAsync(Filing, Shell, Text, Mail.Folders, Message)), "move", IsDisabled: Message.From is null || !Accounts.HasRules(Message.AccountId)),
        new("mail.message.ignore", Text["Ignore"], () => LeaveAsync(IsIgnored ? Filing.StopIgnoringAsync(Message) : FilingDialogs.IgnoreAsync(Filing, Shell, Text, Message)), "mute", IsChecked: IsIgnored, IsDisabled: !Accounts.HasRules(Message.AccountId)),
        new("mail.message.rule", Text["CreateRule"], () => CreateRule.InvokeAsync(Message), "filter", IsDisabled: Message.From is null || !Accounts.HasRules(Message.AccountId)),
        new("mail.message.window", Text["OpenInWindow"], OpenWindowAsync, "window", StartsGroup: true),
        new("mail.message.print", Text["Print"], PrintAsync, "print", IsDisabled: Body is null),
        new("mail.message.aloud", Text["ReadAloud"], ReadAloud, "speaker", IsDisabled: Body is null || IsClosed),
        new("mail.message.text", Text["ShowAsText"], () => Reading.ReloadBodyAsync(Message.Id, asText: true)),
        new("mail.message.original", Text["ShowOriginalColours"], ShowOriginal, IsChecked: showsOriginal || Settings.LightReadingPane || Body?.Info.HasOwnColours == true, IsDisabled: Body?.Info.HasOwnColours != false || Settings.LightReadingPane),
        new("mail.message.details", Text["MessageDetails"], ShowDetails, "note", IsDisabled: Body is null),
        new("mail.message.source", Text["ShowSource"], () => Open($"{Root}/{Message.Id}/raw?inline=true"), "drafts"),
        new("mail.message.save", Text["SaveMessage"], () => Open($"{Root}/{Message.Id}/raw"), "download")
    ];

    /// <summary>As the flag of Outlook has them.</summary>
    private IReadOnlyList<MenuItem> FollowUpItems =>
    [
        new("mail.followUp.flag", Text[Message.IsFlagged ? "Unflag" : "Flag"], () => Mail.ApplyToMessagesAsync([Message], new("setFlagged", !Message.IsFlagged)), "flag"),
        .. LaterTimes.Create(Clock.GetLocalNow(), includesHours: true).Select((entry, index) => new MenuItem($"mail.followUp.{entry.Label}",
            $"{Text[entry.Label]} ({entry.Time.ToString("ddd t", Text.Culture)})", () => FollowUpAsync(entry.Time), "clock", IsDisabled: taskState == "Working", StartsGroup: index == 0)),
        new("mail.followUp.custom", Text["CustomTime"], PickFollowUp, "calendar", IsDisabled: taskState == "Working")
    ];

    private Task PickFollowUp()
    {
        picksFollowUp = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>Only where the operator lets people change the spam filter of the mail server.</summary>
    private MenuItem[] TrustItem => Protection.IsOffered && Message.AccountId == Accounts.Own?.Id && Message.From is { } from
        ? [new("mail.message.trust", Text["TrustSender"], () => TrustAsync(from.Address), "check")] : [];

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>Which domains are the own ones.</summary>
    protected override Task OnInitializedAsync() => Senders.LoadAsync();

    protected override void OnParametersSet()
    {
        if (IsExpanded)
        {
            (Body, HasError, IsLoading) = Reading.GetBody(Message.Id) is var open ? (open.Body, open.HasError, open.IsLoading) : default;
            if (Body?.Info.Receipt is { IsFromSender: true } && Settings.Receipts == "always" && !hasReceiptFailed)
            {
                _ = AnswerReceiptAsync(true, isAutomatic: true);
            }
        }
    }

    private async Task AnswerReceiptAsync(bool sends, bool isAutomatic = false)
    {
        hasReceiptFailed = false;
        hasReceiptFailed = !await Reading.AnswerReceiptAsync(Message.Id, new(sends, isAutomatic, Text.Culture.TwoLetterISOLanguageName));
        StateHasChanged();
    }

    private static string People(IReadOnlyList<MailAddress> people) =>
        string.Join("; ", people.Select(person => person.Name is null ? person.Address : $"{person.Name} <{person.Address}>"));

    private string AddressOf(AttachmentSummary file) => $"{Root}/{Message.Id}/parts/{Uri.EscapeDataString(file.PartId)}";

    private async Task OpenWindowAsync()
    {
        module ??= new(Script, "./Components/Mail/MessageCard.razor.js");
        await module.RunAsync("openWindow", WindowAddress);
    }

    private Task LabelAsync(Category category, bool isOn) => Mail.ApplyToMessagesAsync([Message], new("categorize", isOn, Category: category.Keyword));

    private async Task LeaveAsync(Task<bool> work)
    {
        if (await work)
        {
            await Left.InvokeAsync();
        }
    }

    private async Task BlockAsync()
    {
        var address = Message.From!.Address;
        if (await Shell.ConfirmAsync(Text.Format("BlockQuestion", address), Text["BlockHint"], Text["Block"]))
        {
            Filters.SelectAccount(Message.AccountId);
            if (await Filters.BlockSenderAsync(address, Text["BlockedSenders"]))
            {
                await Mail.ApplyToMessagesAsync([Message], new("markJunk"));
                await Left.InvokeAsync();
            }
            else
            {
                // The page of the rules says what is in the way, for example a filter of another program.
                Shell.OpenSettings("rules");
            }
        }
    }

    private async Task TrustAsync(string address)
    {
        if (!await Shell.ConfirmAsync(Text.Format("TrustQuestion", address), Text["TrustHint"], Text["TrustConfirm"]))
        {
            return;
        }

        trustState = await Protection.ChangeAsync(new(Sender: new(address, IsTrusted: true))) ? "Done" : Protection.Problem == ProblemCodes.ValidationFailed ? "Wrong" : "Failed";
        if (trustState == "Done" && IsInJunk)
        {
            await Mail.ApplyToMessagesAsync([Message], new("markNotJunk"));
            await Left.InvokeAsync();
        }

        StateHasChanged();
    }

    private Task ReadAloud()
    {
        isReadAloud = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>The answer is with the organiser and the event in the calendar, so the message has done its work.</summary>
    private async Task LeaveInvitationAsync()
    {
        if (Settings.DeletesInvitations)
        {
            await DeleteAsync();
        }
    }

    private Task ShowOriginal()
    {
        showsOriginal = !showsOriginal;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task ViewAsync(AttachmentSummary file)
    {
        if (file.IsMessage)
        {
            attached.Push(file);
        }
        else if (AttachedFile.HasContacts(file))
        {
            people = file;
        }
        else if (!RiskyFiles.Contains(file.Name))
        {
            (viewed, read) = (file.IsImage ? file : null, file.IsText ? file : null);
        }
        else if (await Shell.ConfirmAsync(Text.Format("RiskyFileQuestion", file.Name), Text["RiskyFileHint"], Text["Download"]))
        {
            await Open(AddressOf(file));
        }
    }

    private async Task ImportContactsAsync(AttachmentSummary file)
    {
        people = null;

        // The dialog asks for the address book, so it has to know them.
        await Contacts.LoadBooksAsync();
        importing = (Reading.ToFile(Message.Id, file), IsForPeople: true);
    }

    private async Task ImportEventsAsync(AttachmentSummary file)
    {
        await Calendar.OpenAsync();
        importing = (Reading.ToFile(Message.Id, file), IsForPeople: false);
    }

    private Task ShowDetails()
    {
        // Called from an entry of the menu, which renders only itself.
        showsDetails = true;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task UnsubscribeAsync(UnsubscribeOption option)
    {
        if (option is { Kind: "mail", Target: { } address })
        {
            // The person sees what is sent and sends it.
            await Compose.InvokeAsync(new("new", To: [new(null, address)], Subject: option.Subject));
        }
        else if (await Shell.ConfirmAsync(Text.Format("UnsubscribeQuestion", Message.From?.Name ?? Message.From?.Address), Text["UnsubscribeHint"], Text["Unsubscribe"]))
        {
            hasUnsubscribed = await Reading.UnsubscribeAsync(Message.Id);
        }
    }

    private async Task DeleteAsync()
    {
        if (Mail.Folders.FirstOrDefault(folder => folder.Id == Message.FolderId)?.Role is not ("trash" or "junk") || await Shell.ConfirmAsync(Text["DeleteForGood"], Text["DeleteForGoodHint"], Text["Delete"]))
        {
            await Mail.ApplyToMessagesAsync([Message], new("delete"));
        }
    }

    private Task<bool> PrintAsync()
    {
        module ??= new(Script, "./Components/Mail/MessageCard.razor.js");
        var detail = Body!.Message;
        string[][] lines =
        [
            [Text["From"], People(Message.From is { } from ? [from] : [])], [Text["To"], People(detail.To)], .. detail.Cc.Count == 0 ? Array.Empty<string[]>() : [[Text["Cc"], People(detail.Cc)]],
            [Text["SortDate"], Message.ReceivedAt.ToLocalTime().ToString("f", Text.Culture)]
        ];
        return module.RunAsync("print", Body.Html, Reading.SubjectOf(Message) ?? Text["NoSubject"], lines);
    }

    /// <summary>Everybody of the message is asked to come, except the person who makes the event.</summary>
    private async Task CreateEventAsync()
    {
        await Senders.LoadAsync();
        var people = new[] { Message.From }.Concat(Body?.Message.To ?? []).Concat(Body?.Message.Cc ?? []).OfType<MailAddress>()
            .Where(person => Senders.Find(person.Address) is null).DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase);
        Calendar.Seed = new(Reading.SubjectOf(Message) ?? "", Body?.Text.Trim() is { Length: > MaxDescription } text ? $"{text[..MaxDescription]}…" : Body?.Text.Trim() ?? "", [.. people.Take(MaxPeople)]);
        var start = Calendar.Now.Date.AddHours(Calendar.Now.Hour + 1);
        var (from, to) = Settings.Calendar.TimesFrom(start);
        Navigation.NavigateTo(CalendarAddress.ForNewEvent(from, to));
    }

    /// <summary>The subject becomes the title. The link finds the message as long as it is in the mailbox, the rest says how to find it anywhere.</summary>
    private Task CreateTaskAsync() => CreateTaskAsync(null);

    /// <summary>Marks the message and has the task with it say when to come back to it, on the phone as well.</summary>
    private async Task FollowUpAsync(DateTimeOffset time)
    {
        picksFollowUp = false;
        await CreateTaskAsync(time);
        if (taskState == "Done" && !Message.IsFlagged)
        {
            await Mail.ApplyToMessagesAsync([Message], new("setFlagged", true));
        }
    }

    /// <param name="time">When it is due and somebody wants to be reminded. Null for a task without a day.</param>
    private async Task CreateTaskAsync(DateTimeOffset? time)
    {
        // Called from an entry of the menu, which renders only itself.
        taskState = "Working";
        StateHasChanged();
        var sender = Message.From is { } from ? People([from]) : Text["UnknownSender"];
        var notes = string.Join('\n', string.Format(Text.Culture, Text["Todo.FromMail.From"], sender), string.Format(Text.Culture, Text["Todo.FromMail.Date"], Message.ReceivedAt.ToLocalTime().ToString("f", Text.Culture)),
            string.Format(Text.Culture, Text["Todo.FromMail.Subject"], Reading.SubjectOf(Message) ?? Text["NoSubject"]), WindowAddress);
        var title = TaskEdit.CleanTitle(Reading.SubjectOf(Message) ?? "") is { Length: > 0 } subject ? subject : Text["NoSubject"];
        var due = time?.ToLocalTime().DateTime;
        taskState = await Tasks.AddAsync(new(title, Due: due is { } day ? DateOnly.FromDateTime(day) : null, RemindAt: due, Notes: notes, IsForPlace: false)) ? "Done" : Tasks.Problem ?? "offline";
        StateHasChanged();
    }

    /// <summary>What the person has done with the message, with the message they sent if it is known.</summary>
    private IEnumerable<(string Note, string Icon, SentAnswer? Sent)> Done(BodyInfo info)
    {
        if (Message.IsAnswered)
        {
            yield return ("Replied", "reply", info.Reply);
        }

        if (Message.IsForwarded)
        {
            yield return ("Forwarded", "forward", info.Forward);
        }
    }

    /// <summary>In its folder, if the page has one. A message in a window of its own makes room for it.</summary>
    private async Task OpenSentAsync(Guid messageId)
    {
        if (Shell.OpenMessage is { } open && await Mail.FindMessagesAsync([messageId]) is [var message])
        {
            await open(message);
            return;
        }

        Navigation.NavigateTo($"mail/message/{messageId}");
    }

    private Task ToggleOnClick() => CanCollapse ? Toggled.InvokeAsync() : Task.CompletedTask;

    private Task Open(string address)
    {
        Navigation.NavigateTo(address, forceLoad: true);
        return Task.CompletedTask;
    }
}
