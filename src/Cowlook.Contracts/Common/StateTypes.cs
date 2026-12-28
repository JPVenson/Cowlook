namespace Cowlook.Contracts;

/// <summary>Types of data that have a token of their own in the <see cref="StateVector"/>.</summary>
public static class StateTypes
{
    // Counted for the principal.
    public const string Account = "account";
    public const string Settings = "settings";

    // Counted for each account.
    public const string Folder = "folder";
    public const string Message = "message";
    public const string Rules = "rules";

    /// <summary>Automatic replies and forwarding.</summary>
    public const string MailboxSettings = "mailboxSettings";

    public const string Draft = "draft";
    public const string Outbox = "outbox";
    public const string Identity = "identity";

    /// <summary>Older mail was fetched. Nothing has changed for a client, so it is in no vector and in no event.</summary>
    public const string Older = "older";
}
