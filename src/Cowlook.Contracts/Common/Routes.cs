namespace Cowlook.Contracts;

/// <summary>Paths of the unified API, relative to <see cref="ApiPrefix"/> unless noted.</summary>
public static class Routes
{
    public const string ApiPrefix = "api/v1";

    public const string Session = "session";
    public const string SignOut = "session/sign-out";
    public const string EndAllSessions = "sessions/actions/end-all";
    public const string Bootstrap = "bootstrap";
    public const string Accounts = "accounts";
    public const string Folders = "folders";
    public const string FolderEmpty = "actions/empty";
    public const string FolderMarkAllRead = "actions/mark-all-read";
    public const string Messages = "messages";
    public const string MessageWindow = "messages/query";
    public const string MessageList = "messages/get";
    public const string MessageBatch = "messages/batch";
    public const string MessageBody = "body";
    public const string Drafts = "drafts";
    public const string DraftAttachments = "attachments";
    public const string DraftSend = "actions/send";
    public const string DraftStoreCopy = "actions/store-copy";
    public const string Outbox = "outbox";
    public const string OutboxCancel = "actions/cancel";
    public const string OutboxResolve = "actions/resolve";
    public const string Senders = "senders";
    public const string SenderCheck = "senders/actions/check";
    public const string Identities = "identities";
    public const string Signatures = "signatures";
    public const string People = "people";
    public const string TrustedSenders = "trusted-senders";
    /// <summary>Below an account.</summary>
    public const string Rules = "rules";

    public const string RuleScript = "rules/script";
    public const string RuleTakeOver = "rules/actions/take-over";
    public const string RuleRelease = "rules/actions/release";
    public const string RuleRestore = "rules/actions/restore";
    public const string AutomaticReply = "auto-reply";
    public const string Forwarding = "forwarding";
    public const string Threads = "threads";
    public const string Stream = "stream";
    public const string States = "states";
    public const string Settings = "settings";
    public const string ClientErrors = "diagnostics/client-errors";

    /// <summary>Page outside the API.</summary>
    public const string Login = "login";

    /// <summary>Page outside the API that says why somebody is not signed in.</summary>
    public const string SignedOut = "signed-out";
}
