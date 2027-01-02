namespace Cowlook.Contracts;

/// <summary>Paths of the unified API, relative to <see cref="ApiPrefix"/> unless noted.</summary>
public static class Routes
{
    public const string ApiPrefix = "api/v1";

    public const string Session = "session";
    public const string SignOut = "session/sign-out";

    /// <summary>Every browser the person is signed in with.</summary>
    public const string Sessions = "sessions";
    public const string EndAllSessions = "sessions/actions/end-all";
    public const string Bootstrap = "bootstrap";

    /// <summary>Whether this browser is told about news while no tab is open.</summary>
    public const string Notices = "session/notices";
    public const string NoticesTest = "session/notices/actions/test";
    public const string Accounts = "accounts";
    public const string AccountStorage = "storage";
    public const string AccountSync = "actions/sync";
    public const string AccountPassword = "actions/reauthenticate";
    public const string AccountAuthorize = "accounts/actions/authorize";

    /// <summary>Below an account: who sends newsletters, and what is cleared away once a day.</summary>
    public const string Newsletters = "newsletters";
    public const string CleanUps = "clean-ups";
    public const string Dmarc = "dmarc";

    /// <summary>Below an account: addresses the mail server has made up and that end after some time.</summary>
    public const string TemporaryAddresses = "temporary-addresses";
    public const string Protection = "protection";
    public const string Rooms = "rooms";
    public const string MailFetches = "mail-fetches";

    /// <summary>Below an account: what the spam filter has held back.</summary>
    public const string Quarantine = "quarantine";
    public const string QuarantinePreview = "preview";
    public const string QuarantineRelease = "actions/release";

    /// <summary>Mail servers people may add accounts of.</summary>
    public const string BackEnds = "back-ends";
    public const string Folders = "folders";
    public const string FolderEmpty = "actions/empty";
    public const string FolderMarkAllRead = "actions/mark-all-read";
    public const string FolderUndoMarkAllRead = "actions/undo-mark-all-read";
    public const string FolderOrder = "folders/actions/arrange";

    /// <summary>Below a mail folder.</summary>
    public const string FolderShares = "shares";
    public const string Keys = "keys";
    public const string KeyCreate = "keys/actions/create";
    public const string KeyCheck = "keys/query";
    public const string KeyFromMessage = "keys/actions/from-message";
    public const string KeyLookUp = "keys/actions/look-up";
    public const string KeyPublic = "public";
    public const string KeyUnlock = "actions/unlock";
    public const string KeyLock = "actions/lock";
    public const string KeyExport = "actions/export";
    public const string Messages = "messages";
    public const string MessageWindow = "messages/query";
    public const string MessageList = "messages/get";
    public const string MessageCount = "messages/count";
    public const string MessageBatch = "messages/batch";
    public const string MessageBody = "body";
    public const string MessageHeaders = "headers";

    /// <summary>Below a part of a message.</summary>
    public const string AttachmentText = "text";
    public const string AttachedMessage = "message";
    public const string AttachedContacts = "attached-contacts";
    public const string MessageUnsubscribe = "actions/unsubscribe";
    public const string MessageReceipt = "actions/answer-receipt";
    public const string Drafts = "drafts";
    public const string DraftAttachments = "attachments";
    public const string DraftSend = "actions/send";
    public const string DraftAttachMessages = "actions/attach-messages";
    public const string DraftStoreCopy = "actions/store-copy";
    public const string SignaturePictures = "signatures/pictures";
    public const string TextClean = "texts/actions/clean";
    public const string TextPictures = "texts/actions/show-pictures";
    public const string Outbox = "outbox";
    public const string OutboxCancel = "actions/cancel";
    public const string OutboxResolve = "actions/resolve";
    public const string OutboxReschedule = "actions/reschedule";
    public const string OutboxStoreCopy = "actions/store-sent-copy";
    public const string Senders = "senders";
    public const string SenderCheck = "senders/actions/check";
    public const string Identities = "identities";
    public const string Signatures = "signatures";
    public const string People = "people";
    public const string TrustedSenders = "trusted-senders";
    /// <summary>Below an account.</summary>
    public const string Rules = "rules";

    public const string RuleScript = "rules/script";
    public const string RuleMatches = "rules/actions/match";
    public const string RuleTakeOver = "rules/actions/take-over";
    public const string RuleRelease = "rules/actions/release";
    public const string RuleRestore = "rules/actions/restore";
    public const string SogoImport = "sogo-import";
    public const string SogoImportPreview = "sogo-import/actions/preview";
    public const string AutomaticReply = "auto-reply";
    public const string Forwarding = "forwarding";
    public const string Categories = "categories";
    public const string Threads = "threads";
    public const string Stream = "stream";
    public const string States = "states";
    public const string Settings = "settings";

    public const string Calendars = "calendars";
    public const string CalendarRefresh = "calendars/actions/refresh";

    /// <summary>Below a calendar.</summary>
    public const string CalendarImport = "actions/import";
    public const string FolderImport = "actions/import-messages";
    public const string FolderExportCheck = "export-check";
    public const string CalendarPublication = "publication";
    public const string CalendarShares = "sharing";
    public const string CalendarSources = "calendar-sources";

    /// <summary>What colleagues share with the person.</summary>
    public const string SharedCalendars = "shared-calendars";
    public const string BusyTimes = "busy-times/query";
    public const string Events = "events";
    public const string EventWindow = "events/query";
    public const string EventSearch = "events/search";
    public const string EventMove = "actions/move-event";
    public const string EventRespond = "actions/respond";
    public const string Invitation = "invitation";
    public const string InvitationRespond = "invitation/actions/respond";
    public const string InvitationApply = "invitation/actions/apply";
    public const string Reminders = "reminders";
    public const string ReminderSnooze = "reminders/actions/snooze";
    public const string ReminderDismiss = "reminders/actions/dismiss";
    public const string TaskLists = "task-lists";
    public const string Tasks = "tasks";
    public const string TaskWindow = "tasks/query";
    public const string TaskOrder = "tasks/actions/arrange";
    public const string TaskComplete = "actions/complete";
    public const string TaskReopen = "actions/reopen";
    public const string TaskMove = "actions/move-task";
    public const string AddressBooks = "address-books";

    /// <summary>Below an address book.</summary>
    public const string AddressBookShares = "access";
    public const string AddressBookImport = "actions/import-contacts";
    public const string SharedAddressBooks = "shared-address-books";
    public const string Contacts = "contacts";
    public const string ContactWindow = "contacts/query";
    public const string ContactMove = "actions/move-contact";
    public const string ContactMerge = "actions/merge";
    public const string ContactDuplicates = "contact-duplicates";
    public const string ContactPhotos = "contact-photos";
    public const string ClientErrors = "diagnostics/client-errors";

    /// <summary>Page outside the API.</summary>
    public const string Login = "login";

    /// <summary>Page outside the API that says why somebody is not signed in.</summary>
    public const string SignedOut = "signed-out";
}
