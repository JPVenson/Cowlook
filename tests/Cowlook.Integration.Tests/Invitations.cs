using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace Cowlook.Integration.Tests;

/// <summary>Messages about meetings as other programs send them.</summary>
internal static class Invitations
{
    /// <param name="to">The invited person.</param>
    /// <param name="lines">Further properties of the event.</param>
    public static MimeMessage Letter(string method, string to, string uid, string title, string start = ":20270104T090000Z", string end = ":20270104T100000Z",
        string from = "ben@example.org", string organizer = "ben@example.org", string partstat = "NEEDS-ACTION", int sequence = 0, string stamp = "20261220T080000Z", params string[] lines)
    {
        var text = CalendarSamples.Calendar($"""
            BEGIN:VEVENT
            UID:{uid}
            DTSTAMP:{stamp}
            SEQUENCE:{sequence}
            DTSTART{start}
            DTEND{end}
            SUMMARY:{title}
            ORGANIZER;CN=Organiser:mailto:{organizer}
            ATTENDEE;PARTSTAT={partstat};RSVP=TRUE:mailto:{to}
            {string.Join('\n', lines.Append("X-MAILER:other"))}
            END:VEVENT
            """, method);
        var part = new TextPart("calendar") { Text = text.ReplaceLineEndings("\r\n") };
        part.ContentType.Parameters.Add("method", method);
        var letter = MailServer.Letter(title, from: from, to: to);
        letter.Body = new MultipartAlternative { new TextPart("plain") { Text = title }, part };
        return letter;
    }

    /// <summary>
    /// Dovecot does not count the folder again that a connection has open, and opening a message leaves its folder open. New mail in it
    /// would stay unseen, so another folder is opened.
    /// </summary>
    public static Task LeaveFolderAsync(IServiceProvider services, AccountScope account) => services.GetRequiredService<IMailboxEngine>().RunAsync(
        account, JobPriority.Interactive, (store, _) => store.ListUidsAsync("Sent", onlyUnread: false, CancellationToken.None), CancellationToken.None);
}
