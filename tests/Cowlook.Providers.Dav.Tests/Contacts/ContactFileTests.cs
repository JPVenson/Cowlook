using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Contacts;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Contacts;

/// <summary>Files with contacts as phones and other programs write them.</summary>
public sealed class ContactFileTests
{
    private static readonly ContactFileReader Reader = new(new ContactCardEditor());
    private static readonly ContactCardParser Parser = new();

    [Fact]
    public void An_old_phone_writes_version_two()
    {
        var item = Assert.Single(Read(
            "BEGIN:VCARD\r\nVERSION:2.1\r\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:M=C3=BCller;J=C3=B6rg;;Dr.;\r\nFN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:Dr. J=C3=B6rg M=C3=\r\n=BCller, Hafen\r\n"
            + "TEL;CELL:+49 170 1\r\nTEL;WORK;FAX:+49 40 2\r\nEMAIL;HOME;PREF:joerg@example.org\r\nADR;HOME;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:;;Kai 1=0AHinterhaus;Hamburg;;20457;\r\n"
            + "NOTE;ENCODING=QUOTED-PRINTABLE:a, b; c=\r\n=0Ad\r\nBDAY:1990-05-17\r\nORG:Harbour, Ltd;Ropes\r\nPHOTO;ENCODING=BASE64;JPEG:/9j/4AAQSkZJRgABAQAAAQ\r\n ABAAD/2wBDAAg=\r\n\r\nX-CUSTOM:x\r\nEND:VCARD\r\n"));
        var contact = Parse(item);
        Assert.Contains("VERSION:3.0\r\n", item.Raw, StringComparison.Ordinal);
        Assert.Contains("X-CUSTOM:x\r\n", item.Raw, StringComparison.Ordinal);
        Assert.Equal((new ContactName("Müller", "Jörg", null, "Dr.", null), "Dr. Jörg Müller, Hafen", "a, b; c\nd"), (contact.Name, contact.DisplayName, contact.Note));
        Assert.Equal([("+49 170 1", PhoneKind.Mobile, ContactValueUse.Other), ("+49 40 2", PhoneKind.Fax, ContactValueUse.Work)], contact.Phones.Select(phone => (phone.Number, phone.Kind, phone.Use)));
        Assert.Equal([new ContactEmail("joerg@example.org", ContactValueUse.Home, IsPreferred: true)], contact.Emails);
        Assert.Equal(("Kai 1\nHinterhaus", "Hamburg", "20457"), (contact.Addresses[0].Street, contact.Addresses[0].City, contact.Addresses[0].PostalCode));
        Assert.Equal((new ContactBirthday(1990, 5, 17), "Harbour, Ltd"), (contact.Birthday, contact.Organization!.Name));
        Assert.Equal(0xFF, Parser.ReadPhoto(item.Raw, ParseLimits.Stored)![0]);
    }

    [Fact]
    public void Version_four_becomes_version_three_and_the_other_way_round()
    {
        const string Four = "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:uuid:7\r\nKIND:org\r\nFN:Harbour\r\nEMAIL;PREF=1:a@example.org\r\nTEL;TYPE=cell;VALUE=uri:tel:+49-1\r\nBDAY:--0517\r\nPHOTO:data:image/png;base64,iVBORw0KGgo=\r\nURL:https://example.org\r\nEND:VCARD\r\n";
        var item = Assert.Single(Read(Four));
        var contact = Parse(item);
        Assert.Equal(("urn:uuid:7", ContactKind.Organization, true, "+49-1"), (item.Uid, contact.Kind, contact.Emails[0].IsPreferred, contact.Phones[0].Number));
        Assert.Equal(new ContactBirthday(null, 5, 17), contact.Birthday);
        Assert.Contains("PHOTO;ENCODING=b;TYPE=PNG:", item.Raw, StringComparison.Ordinal);
        Assert.Contains("URL:https://example.org\r\n", item.Raw, StringComparison.Ordinal);
        Assert.Contains("PHOTO:data:image/png", Assert.Single(Read(item.Raw, ContactCardVersion.V4)).Raw, StringComparison.Ordinal);

        // What needs no change gets none.
        Assert.Equal(item.Raw, Assert.Single(Read(item.Raw)).Raw);
        Assert.Equal(Four, Assert.Single(Read(Four, ContactCardVersion.V4)).Raw);
    }

    [Fact]
    public void Everybody_is_there_once_and_lists_come_behind_the_people_they_name()
    {
        const string File = "BEGIN:VCARD\nVERSION:3.0\nUID:l\nX-ADDRESSBOOKSERVER-KIND:group\nFN:Crew\nNOTE:All\nX-ADDRESSBOOKSERVER-MEMBER:urn:uuid:a\nEND:VCARD\n"
            + "BEGIN:VCARD\nVERSION:3.0\nUID:a\nN:Pier;Ann;;;\nEMAIL:ann@example.org\nEND:VCARD\nBEGIN:VCARD\nVERSION:3.0\nUID:a\nFN:Again\nEND:VCARD\nBEGIN:VCARD\nVERSION:3.0\nFN:No id\nEND:VCARD\n";
        var items = Read(File);
        Assert.Equal(["a", "cowlook-", "l"], items.Select(item => item.Uid.StartsWith("cowlook-", StringComparison.Ordinal) ? "cowlook-" : item.Uid));
        Assert.Equal("Ann Pier", Parse(items[0]).DisplayName);
        Assert.Equal(("Crew", "All", new ContactMember(null, null, "a")), (items[2].List!.DisplayName, items[2].List!.Note, Assert.Single(items[2].List!.Members)));

        // The same file has the same ids the next time.
        Assert.Equal(items.Select(item => (item.Uid, item.Name)), Read(File).Select(item => (item.Uid, item.Name)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("First Name,Last Name\nAnn,Pier\n")]
    [InlineData("BEGIN:VCALENDAR\nEND:VCALENDAR\n")]
    public void Something_else_is_refused(string text) => Assert.Equal(ProviderErrorKind.Rejected, Assert.Throws<ProviderException>(() => Read(text)).Kind);

    private static IReadOnlyList<ContactFileItem> Read(string text, ContactCardVersion version = ContactCardVersion.V3) => Reader.Read(Encoding.UTF8.GetBytes(text), version);

    private static Contact Parse(ContactFileItem item) => Parser.Parse(item.Raw, ParseLimits.Stored).Contact!;
}
