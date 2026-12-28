using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Tests.Calendars;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Contacts;

public sealed class ContactCardTests
{
    private static readonly ContactCardParser Parser = new();
    private static readonly ContactCardEditor Editor = new();

    /// <summary>Version 3 as Apple's programs write it.</summary>
    private static readonly string Version3 = Card("VERSION:3.0", "PRODID:-//Apple Inc.//macOS//EN", "N:Müller;Jörg;Karl,Heinz;Dr.;", "FN:Dr. Jörg Müller",
        "NICKNAME:Jö", "ORG:ACME\\, Inc.;Development;Tools", "TITLE:Engineer", "item1.EMAIL;type=INTERNET;type=pref:joerg@example.org",
        "item1.X-ABLabel:_$!<School>!$_", "EMAIL;TYPE=INTERNET,WORK:work@example.org", "TEL;TYPE=CELL,VOICE:+49 170 1", "TEL;FAX;WORK:+49 30 2",
        "NOTE:Line 1\\nLine 2\\, end", "PHOTO;ENCODING=b;TYPE=JPEG:QUJDREVG", "X-SOCIALPROFILE;type=x:https://example.org/j", "item2.ADR;type=HOME:;;Street 1;Town;;1;",
        "item2.X-ABADR:de", "BDAY;X-APPLE-OMIT-YEAR=1604:1604-05-17", "CATEGORIES:Friends,Work", "UID:c1", "REV:2026-12-01T10:00:00Z");

    private static readonly string Version4 = Card("VERSION:4.0", "UID:urn:uuid:4", "KIND:individual", "FN;PID=1.1:Ann Lee", "N:Lee;Ann;;;",
        "EMAIL;PREF=1;TYPE=home:ann@example.org", "TEL;VALUE=uri;TYPE=\"cell,home\":tel:+1-555;ext=1", "PHOTO:data:image/png;base64,QUJDREVG", "REV:20261201T100000Z");

    [Fact]
    public void Version_3_is_read()
    {
        var contact = Read(Version3);
        Assert.Equal(("c1", ContactKind.Person, "Dr. Jörg Müller", "Jö", "Engineer", "Line 1\nLine 2, end"),
            (contact.Uid, contact.Kind, contact.DisplayName, contact.Nickname, contact.JobTitle, contact.Note));
        Assert.Equal(new ContactName("Müller", "Jörg", "Karl, Heinz", "Dr.", null), contact.Name);
        Assert.Equal([new("joerg@example.org", ContactValueUse.Other, true, "School"), new ContactEmail("work@example.org", ContactValueUse.Work)], contact.Emails);
        Assert.Equal([new("+49 170 1", PhoneKind.Mobile), new ContactPhone("+49 30 2", PhoneKind.Fax, ContactValueUse.Work)], contact.Phones);
        Assert.Equal([new ContactAddress("Street 1", "1", "Town", null, null, Use: ContactValueUse.Home)], contact.Addresses);
        Assert.Equal(new ContactBirthday(null, 5, 17), contact.Birthday);
        Assert.Equal("ACME, Inc.", contact.Organization!.Name);
        Assert.Equal(["Development", "Tools"], contact.Organization.Units);
        Assert.Equal(new ContactPhoto(null, "image/jpeg", 6), contact.Photo);
        Assert.Equal("ABCDEF"u8.ToArray(), Parser.ReadPhoto(Version3, ParseLimits.Stored));
        Assert.Equal(["Friends", "Work"], contact.Categories);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 10, 0), contact.LastModifiedAt);
    }

    [Fact]
    public void Version_4_is_read()
    {
        var contact = Read(Version4);
        Assert.Equal(("Ann Lee", new ContactName("Lee", "Ann", null, null, null)), (contact.DisplayName, contact.Name));
        Assert.Equal([new ContactEmail("ann@example.org", ContactValueUse.Home, true)], contact.Emails);
        Assert.Equal([new ContactPhone("+1-555", PhoneKind.Mobile, ContactValueUse.Home)], contact.Phones);
        Assert.Equal(new ContactPhoto(null, "image/png", 6), contact.Photo);
        Assert.Equal("ABCDEF"u8.ToArray(), Parser.ReadPhoto(Version4, ParseLimits.Stored));
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 10, 0), contact.LastModifiedAt);
    }

    [Theory]
    [InlineData("PHOTO;VALUE=uri:https://example.org/p.jpg", "https://example.org/p.jpg")]
    [InlineData("PHOTO:file:///etc/passwd", null)]
    [InlineData("PHOTO;ENCODING=b:!!!", null)]
    [InlineData("PHOTO:data:nonsense", null)]
    public void A_photo_is_a_web_link_or_nothing(string line, string? uri)
    {
        var text = Card("VERSION:3.0", "FN:X", line);
        Assert.Equal(uri, Read(text).Photo!.Uri);
        Assert.Null(Parser.ReadPhoto(text, ParseLimits.Stored));
    }

    [Theory]
    [InlineData(ContactCardVersion.V3, "PHOTO;ENCODING=b;TYPE=JPEG:/9j/")]
    [InlineData(ContactCardVersion.V4, "PHOTO:data:image/jpeg;base64,/9j/")]
    public void A_picture_is_written_as_its_version_wants_it_and_replaces_the_old_one(ContactCardVersion version, string line)
    {
        byte[] picture = [0xFF, 0xD8, 0xFF, .. Enumerable.Repeat((byte)7, 5_000)];
        var raw = Editor.Create(new() { Uid = "1", DisplayName = "Ann", Photo = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A] }, version, Samples.Now);
        var changed = Editor.Update(raw, new() { Photo = picture }, Samples.Now);
        Assert.Contains(line, changed, StringComparison.Ordinal);
        Assert.DoesNotContain("PNG", changed, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(picture, Parser.ReadPhoto(changed, ParseLimits.Stored));
        Assert.Null(Read(Editor.Update(changed, new() { RemovePhoto = true }, Samples.Now)).Photo);
        Assert.Throws<ArgumentException>(() => Editor.Update(raw, new() { Photo = [1, 2, 3] }, Samples.Now));
    }

    [Fact]
    public void Distribution_lists_have_members()
    {
        var sogo = Read("BEGIN:VLIST\r\nUID:l1\r\nVERSION:1.0\r\nFN:Team\r\nCARD;EMAIL=joerg@example.org;FN=Joerg:c1.vcf\r\nEND:VLIST");
        Assert.Equal((ContactKind.List, "Team"), (sogo.Kind, sogo.DisplayName));
        Assert.Equal([new ContactMember("joerg@example.org", "Joerg", "c1.vcf")], sogo.Members);
        var standard = Read(Card("VERSION:4.0", "KIND:group", "FN:All", "MEMBER:urn:uuid:4", "MEMBER:mailto:x@example.org"));
        Assert.Equal([new ContactMember(null, null, "4"), new ContactMember("x@example.org", null, null)], standard.Members);
        Assert.Equal(ContactKind.List, Read(Card("VERSION:3.0", "X-ADDRESSBOOKSERVER-KIND:group", "FN:Old")).Kind);
    }

    [Fact]
    public void A_list_of_SOGo_is_written_in_its_form_and_keeps_what_is_not_touched()
    {
        ContactMember ann = new("ann@example.org", "Pier, Ann; Dr.", "a 1.vcf"), ben = new("ben@example.org", "Größe", "b.vcf"), cleo = new("cleo@example.org", null, "c.vcf");
        var raw = Editor.CreateList(new("l1", "Harbour; all", "Two\nlines", [ann, ben]), ContactListFormat.SogoList, ContactCardVersion.V3, Samples.Now);
        Assert.StartsWith("BEGIN:VLIST\r\nUID:l1\r\nVERSION:1.0\r\n", raw, StringComparison.Ordinal);
        Assert.Contains("CARD;EMAIL=ann@example.org;FN=\"Pier, Ann; Dr.\":a 1.vcf\r\n", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("REV", raw, StringComparison.Ordinal);
        var list = Read(raw);
        Assert.Equal((ContactKind.List, "Harbour; all", "Two\nlines"), (list.Kind, list.DisplayName, list.Note));
        Assert.Equal([ann, ben], list.Members);

        // What another program wrote stays as it is, also the line of a member that stays.
        var foreign = raw.Replace("CARD;EMAIL=ben", "NICKNAME:harb\r\nCARD;X-OLD=1;EMAIL=ben", StringComparison.Ordinal);
        Assert.Equal(foreign, Editor.Update(foreign, new() { Members = [ben, ann], DisplayName = "Harbour; all" }, Samples.Now));
        var changed = Editor.Update(foreign, new() { Members = [ben, cleo], DisplayName = "Harbour", Note = new(null) }, Samples.Now);
        Assert.Equal([ben, cleo], Read(changed).Members);
        Assert.Contains("NICKNAME:harb\r\nCARD;X-OLD=1;EMAIL=ben", changed, StringComparison.Ordinal);
        Assert.Contains("FN:Harbour\r\n", changed, StringComparison.Ordinal);
        Assert.DoesNotContain("DESCRIPTION", changed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ContactCardVersion.V3, "X-ADDRESSBOOKSERVER-KIND:group", "X-ADDRESSBOOKSERVER-MEMBER:urn:uuid:4")]
    [InlineData(ContactCardVersion.V4, "KIND:group", "MEMBER:urn:uuid:4")]
    public void Elsewhere_a_list_is_a_card(ContactCardVersion version, string kind, string member)
    {
        ContactMember four = new(null, null, "4"), nobody = new("x@example.org", null, null);
        var raw = Editor.CreateList(new("l1", "Harbour", "Notes", [four]), ContactListFormat.Card, version, Samples.Now);
        Assert.Contains($"{kind}\r\n", raw, StringComparison.Ordinal);
        Assert.Contains($"{member}\r\n", raw, StringComparison.Ordinal);
        Assert.Contains("REV:", raw, StringComparison.Ordinal);
        var changed = Read(Editor.Update(raw, new() { DisplayName = "Quay", Members = [four, nobody] }, Samples.Now));
        Assert.Equal((ContactKind.List, "Quay", "Quay", "Notes"), (changed.Kind, changed.DisplayName, changed.Name!.Family, changed.Note));
        Assert.Equal([four, nobody], changed.Members);
    }

    [Theory]
    [InlineData("N:Lee;Ann;;;", "Ann Lee")]
    [InlineData("ORG:ACME", "ACME")]
    [InlineData("EMAIL:x@example.org", "x@example.org")]
    [InlineData("TEL:123", "123")]
    [InlineData("X-A:1", "")]
    public void A_name_is_found_somewhere(string line, string expected) => Assert.Equal(expected, Read(Card("VERSION:3.0", line)).DisplayName);

    [Fact]
    public void Unreadable_text_is_reported()
    {
        Assert.Equal(new(ParseStatus.Failed, null), Parser.Parse("nonsense", ParseLimits.Stored));
        Assert.Equal(new(ParseStatus.Failed, null), Parser.Parse(Samples.Event("DTSTART:20270104"), ParseLimits.Stored));
        Assert.Equal(new(ParseStatus.TooLarge, null), Parser.Parse(Version3, new(10, 10, 10, 10, 10)));
    }

    [Fact]
    public void An_edit_without_a_difference_returns_the_same_text()
    {
        foreach (var text in new[] { Version3, Version4 })
        {
            var contact = Read(text);
            Assert.Same(text, Editor.Update(text, new()
            {
                DisplayName = contact.DisplayName,
                Name = contact.Name,
                Emails = contact.Emails,
                Phones = contact.Phones,
                Addresses = contact.Addresses,
                Birthday = new(contact.Birthday),
                Organization = contact.Organization,
                JobTitle = contact.JobTitle,
                Note = contact.Note
            }, Samples.Now));
        }
    }

    [Fact]
    public void Edits_change_their_own_lines()
    {
        AssertUpdate(Version3, new() { DisplayName = "Jörg", Note = new(null), JobTitle = "Head, Tools" },
            "-FN:Dr. Jörg Müller", "+FN:Jörg", "-TITLE:Engineer", "+TITLE:Head\\, Tools", "-NOTE:Line 1\\nLine 2\\, end");
        AssertUpdate(Version3, new() { Name = new(new ContactName("Müller-Lüdenscheidt", "Jörg", null, null, null)), Organization = new(null), RemovePhoto = true },
            "-N:Müller;Jörg;Karl,Heinz;Dr.;", "+N:Müller-Lüdenscheidt;Jörg;;;", "-ORG:ACME\\, Inc.;Development;Tools", "-PHOTO;ENCODING=b;TYPE=JPEG:QUJDREVG");
        AssertUpdate(Version3, new() { Emails = [new("work@example.org", ContactValueUse.Home), new("new@example.org", ContactValueUse.Work, true, "Club")] },
            "-item1.EMAIL;type=INTERNET;type=pref:joerg@example.org", "-item1.X-ABLabel:_$!<School>!$_", "-EMAIL;TYPE=INTERNET,WORK:work@example.org",
            "+EMAIL;TYPE=INTERNET,HOME:work@example.org", "+item1.EMAIL;TYPE=INTERNET,WORK,PREF:new@example.org", "+item1.X-ABLabel:Club");
        AssertUpdate(Version4, new() { Emails = [new("ann@example.org", ContactValueUse.Work)], Phones = [new("+1-555", PhoneKind.Voice), new("7", PhoneKind.Mobile)] },
            "-EMAIL;PREF=1;TYPE=home:ann@example.org", "-TEL;VALUE=uri;TYPE=\"cell,home\":tel:+1-555;ext=1", "+EMAIL;TYPE=work:ann@example.org",
            "+TEL;VALUE=uri;TYPE=voice:tel:+1-555;ext=1", "+TEL;TYPE=cell:7");
    }

    [Theory]
    [InlineData(ContactCardVersion.V3)]
    [InlineData(ContactCardVersion.V4)]
    public void A_new_contact_can_be_read_back(ContactCardVersion version)
    {
        var draft = new ContactDraft
        {
            Uid = "new",
            DisplayName = "Lee, Ann",
            Name = new("Lee", "Ann", null, null, "Jr."),
            Emails = [new("ann@example.org", ContactValueUse.Work, true), new("a@example.org", Label: "Club")],
            Phones = [new("+1 555", PhoneKind.Mobile, ContactValueUse.Home)],
            Addresses = [new("1 Main St; Suite 2\nRear", "12345", "Springfield, IL", null, "USA", Use: ContactValueUse.Work, IsPreferred: true), new(null, null, "Rome", null, null, Label: "Summer")],
            WebAddresses = [new("https://example.org/a,b;c?d=1", ContactValueUse.Work, true), new("https://example.net", Label: "Club")],
            Birthday = new(1815, 12, 10),
            Organization = new("ACME; Ltd.", ["Tools"]),
            JobTitle = "Engineer",
            Note = "a\nb"
        };
        var text = Editor.Create(draft, version, Samples.Now);
        Assert.StartsWith($"BEGIN:VCARD\r\nVERSION:{(version == ContactCardVersion.V3 ? "3.0" : "4.0")}\r\n", text, StringComparison.Ordinal);
        var contact = Read(text);
        Assert.Equal((draft.Uid, draft.DisplayName, draft.Name, draft.JobTitle, draft.Note), (contact.Uid, contact.DisplayName, contact.Name, contact.JobTitle, contact.Note));
        Assert.Equal(draft.Emails, contact.Emails);
        Assert.Equal(draft.Phones, contact.Phones);
        Assert.Equal(draft.Addresses, contact.Addresses);
        Assert.Equal(draft.WebAddresses, contact.WebAddresses);
        Assert.Contains("https://example.org/a,b;c?d=1\r\n", text, StringComparison.Ordinal);
        Assert.Equal(draft.Birthday, contact.Birthday);
        Assert.Equal(("ACME; Ltd.", "Tools"), (contact.Organization!.Name, contact.Organization.Units.Single()));
        Assert.Equal(Samples.Now, contact.LastModifiedAt);
    }

    [Fact]
    public void Web_addresses_are_read_from_every_program_and_change_their_own_lines()
    {
        var text = Card("VERSION:3.0", "UID:w", "N:Pier;Ann;;;", "FN:Ann Pier", "item1.URL;type=pref:http\\://www.example.org", "item1.X-ABLabel:_$!<HomePage>!$_", "URL;TYPE=WORK;X-A=1:ftp://example.org/ann");
        var pages = Read(text).WebAddresses;
        Assert.Equal([new("http://www.example.org", IsPreferred: true, Label: "HomePage"), new ContactWebAddress("ftp://example.org/ann", ContactValueUse.Work)], pages);
        AssertUpdate(text, new() { WebAddresses = pages });
        AssertUpdate(text, new() { WebAddresses = [pages[1] with { Use = ContactValueUse.Home }, new("https://example.net")] },
            "-item1.URL;type=pref:http\\://www.example.org", "-item1.X-ABLabel:_$!<HomePage>!$_", "-URL;TYPE=WORK;X-A=1:ftp://example.org/ann",
            "+URL;TYPE=HOME;X-A=1:ftp://example.org/ann", "+URL:https://example.net");
    }

    [Fact]
    public void Addresses_and_birthdays_change_their_own_lines()
    {
        var old = Read(Version3).Addresses[0];
        AssertUpdate(Version3, new() { Addresses = [old with { Use = ContactValueUse.Work }] }, "-item2.ADR;type=HOME:;;Street 1;Town;;1;", "+item2.ADR;TYPE=WORK:;;Street 1;Town;;1;");
        AssertUpdate(Version3, new() { Addresses = [old, new("Quay 2", null, "Hamburg", null, null)] }, "+ADR:;;Quay 2;Hamburg;;;");
        AssertUpdate(Version3, new() { Addresses = [] }, "-item2.ADR;type=HOME:;;Street 1;Town;;1;", "-item2.X-ABADR:de");
        AssertUpdate(Version3, new() { Birthday = new(new ContactBirthday(1990, 5, 17)) }, "-BDAY;X-APPLE-OMIT-YEAR=1604:1604-05-17", "+BDAY:1990-05-17");
        AssertUpdate(Version3, new() { Birthday = new(null) }, "-BDAY;X-APPLE-OMIT-YEAR=1604:1604-05-17");
        AssertUpdate(Version4, new() { Birthday = new(new ContactBirthday(null, 2, 29)) }, "+BDAY:--0229");
        AssertUpdate(Version4, new() { Birthday = new(new ContactBirthday(1990, 5, 7)) }, "+BDAY:19900507");
    }

    [Theory]
    [InlineData("BDAY:1990-05-17", 1990, 5, 17)]
    [InlineData("BDAY;VALUE=date:19900517", 1990, 5, 17)]
    [InlineData("BDAY:1990-05-17T00:00:00Z", 1990, 5, 17)]
    [InlineData("BDAY:--0229", null, 2, 29)]
    [InlineData("BDAY:--02-29", null, 2, 29)]
    [InlineData("BDAY:1604-05-17", 1604, 5, 17)]
    [InlineData("BDAY:1990-02-30", null, 0, 0)]
    [InlineData("BDAY:0000-01-01", null, 0, 0)]
    [InlineData("BDAY;VALUE=text:circa 1800", null, 0, 0)]
    [InlineData("BDAY:1990", null, 0, 0)]
    [InlineData("BDAY:", null, 0, 0)]
    public void A_birthday_is_a_real_date_or_nothing(string line, int? year, int month, int day)
    {
        var text = Card("VERSION:3.0", "N:;;;;", "FN:X", line);
        Assert.Equal(month == 0 ? null : new ContactBirthday(year, month, day), Read(text).Birthday);

        // What nobody can read is not thrown away by a change of something else.
        Assert.Contains(line, Editor.Update(text, new() { Note = "x", Birthday = new(Read(text).Birthday) }, Samples.Now), StringComparison.Ordinal);
    }

    [Fact]
    public void Version_3_always_has_a_name()
    {
        var draft = new ContactDraft { Uid = "x", DisplayName = "ACME" };
        Assert.Contains("\r\nN:;;;;\r\n", Editor.Create(draft, ContactCardVersion.V3, Samples.Now), StringComparison.Ordinal);
        Assert.DoesNotContain("\r\nN:", Editor.Create(draft, ContactCardVersion.V4, Samples.Now), StringComparison.Ordinal);
    }

    private static string Card(params string[] lines) => string.Join("\r\n", ["BEGIN:VCARD", .. lines, "END:VCARD", ""]);

    private static Contact Read(string text) => Parser.Parse(text, ParseLimits.Stored).Contact!;

    private static void AssertUpdate(string text, ContactPatch patch, params string[] expected) =>
        Assert.Equal(expected.Order(StringComparer.Ordinal), TextDifference.Between(text, Editor.Update(text, patch, Samples.Now))
            .Where(line => !line[1..].StartsWith("REV:", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
}
