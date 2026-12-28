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
    public const string Category = "category";

    /// <summary>The list of calendars and task lists, their names, colours and order.</summary>
    public const string Calendar = "calendar";
    public const string Event = "event";
    public const string Task = "task";

    /// <summary>What is due and what was snoozed or dismissed.</summary>
    public const string Reminder = "reminder";
    public const string AddressBook = "addressBook";
    public const string Contact = "contact";

    /// <summary>Older mail was fetched. Nothing has changed for a client, so it is in no vector and in no event.</summary>
    public const string Older = "older";
}
