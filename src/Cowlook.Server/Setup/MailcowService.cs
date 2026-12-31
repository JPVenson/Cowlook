namespace Cowlook.Server.Setup;

/// <summary>What cowlook needs of mailcow. Each can be at a place of its own. The names are those of the settings.</summary>
internal enum MailcowService
{
    /// <summary>The web pages: signing in, and the API.</summary>
    Web,

    /// <summary>Calendars, tasks and address books of SOGo. mailcow serves them from its web server.</summary>
    Dav,
    Imap,
    Smtp,
    Sieve
}
