namespace Cowlook.Integration.Tests;

/// <summary>Entries as other programs write them.</summary>
internal static class CalendarSamples
{
    /// <summary>A calendar with an event and a task, and an address book with a contact, made by another program.</summary>
    public static async Task FillAsync(string user, string eventUid, string taskUid, string contactUid, DavServer? at = null)
    {
        var dav = at ?? DavServer.Current;
        await CreateCalendarAsync(user, "private", at);
        await dav.PutAsync(user, $"{user}/private/event.ics", Event(eventUid, "Private event"));
        await dav.PutAsync(user, $"{user}/private/task.ics", $"""
            BEGIN:VCALENDAR
            VERSION:2.0
            PRODID:-//Phone//EN
            BEGIN:VTODO
            UID:{taskUid}
            DTSTAMP:20261201T080000Z
            SUMMARY:Private task
            END:VTODO
            END:VCALENDAR

            """);
        await CreateBookAsync(user, "book", at);
        await dav.PutAsync(user, $"{user}/book/contact.vcf", Contact(contactUid, "Private Person"), "text/vcard; charset=utf-8");
    }

    public static async Task CreateCalendarAsync(string user, string name, DavServer? at = null)
    {
        using var response = await (at ?? DavServer.Current).SendAsync(user, "MKCALENDAR", $"{user}/{name}/", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <C:mkcalendar xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav">
              <D:set><D:prop><D:displayname>{name}</D:displayname></D:prop></D:set>
            </C:mkcalendar>
            """, "application/xml; charset=utf-8");
        response.EnsureSuccessStatusCode();
    }

    public static async Task CreateBookAsync(string user, string name, DavServer? at = null)
    {
        using var response = await (at ?? DavServer.Current).SendAsync(user, "MKCOL", $"{user}/{name}/", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <D:mkcol xmlns:D="DAV:" xmlns:C="urn:ietf:params:xml:ns:carddav">
              <D:set><D:prop><D:resourcetype><D:collection/><C:addressbook/></D:resourcetype><D:displayname>{name}</D:displayname></D:prop></D:set>
            </D:mkcol>
            """, "application/xml; charset=utf-8");
        response.EnsureSuccessStatusCode();
    }

    /// <param name="lines">Further properties.</param>
    /// <param name="start">With its parameters, for example <c>;TZID=Europe/Berlin:20270104T090000</c>.</param>
    public static string Event(string uid, string title, string start = ":20270104T090000Z", string end = ":20270104T100000Z", params string[] lines) => Calendar($"""
        BEGIN:VEVENT
        UID:{uid}
        DTSTAMP:20261201T080000Z
        DTSTART{start}
        DTEND{end}
        SUMMARY:{title}
        {string.Join('\n', lines.Append("X-PHONE:keep"))}
        END:VEVENT
        """);

    public static string Calendar(string content, string? method = null) =>
        $"BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//Phone//EN\n{(method is null ? "" : $"METHOD:{method}\n")}{content}\nEND:VCALENDAR\n";

    public static string Contact(string uid, string name, params string[] lines) =>
        $"BEGIN:VCARD\nVERSION:3.0\nUID:{uid}\nFN:{name}\nN:{string.Join(';', name.Split(' ').Reverse())};;;\n{string.Join('\n', lines.Append("X-PHONE:keep"))}\nEND:VCARD\n";
}
