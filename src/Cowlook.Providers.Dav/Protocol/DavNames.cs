using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>XML names of WebDAV, CalDAV, CardDAV and their common extensions.</summary>
internal static class DavNames
{
    public static readonly XNamespace Dav = "DAV:";
    public static readonly XNamespace CalDav = "urn:ietf:params:xml:ns:caldav";
    public static readonly XNamespace CardDav = "urn:ietf:params:xml:ns:carddav";
    public static readonly XNamespace CalendarServer = "http://calendarserver.org/ns/";
    /// <summary>What SOGo adds to the standards.</summary>
    public static readonly XNamespace Inverse = "urn:inverse:params:xml:ns:inverse-dav";
    public static readonly XNamespace Apple = "http://apple.com/ns/ical/";

    public static readonly XName ResourceType = Dav + "resourcetype";
    public static readonly XName DisplayName = Dav + "displayname";
    public static readonly XName ETag = Dav + "getetag";
    public static readonly XName LastModified = Dav + "getlastmodified";
    public static readonly XName Href = Dav + "href";
    public static readonly XName Owner = Dav + "owner";
    public static readonly XName Privileges = Dav + "current-user-privilege-set";
    public static readonly XName CurrentPrincipal = Dav + "current-user-principal";
    public static readonly XName SupportedReports = Dav + "supported-report-set";
    public static readonly XName SyncToken = Dav + "sync-token";
    public static readonly XName CollectionTag = CalendarServer + "getctag";

    public static readonly XName Calendar = CalDav + "calendar";
    public static readonly XName CalendarHome = CalDav + "calendar-home-set";
    public static readonly XName UserAddresses = CalDav + "calendar-user-address-set";
    public static readonly XName CalendarData = CalDav + "calendar-data";
    public static readonly XName CalendarDescription = CalDav + "calendar-description";
    public static readonly XName Components = CalDav + "supported-calendar-component-set";

    /// <summary>Whether a calendar counts when somebody asks if its owner is busy (RFC 6638, 9.1).</summary>
    public static readonly XName Transparency = CalDav + "schedule-calendar-transp";
    public static readonly XName MaxCalendarSize = CalDav + "max-resource-size";
    public static readonly XName CalendarColor = Apple + "calendar-color";

    public static readonly XName AddressBook = CardDav + "addressbook";
    public static readonly XName AddressBookHome = CardDav + "addressbook-home-set";
    public static readonly XName AddressData = CardDav + "address-data";
    public static readonly XName Directory = CardDav + "directory";
}
