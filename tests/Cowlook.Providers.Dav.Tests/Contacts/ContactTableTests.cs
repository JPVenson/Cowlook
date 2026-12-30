using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Contacts;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Contacts;

/// <summary>Tables with contacts, as Outlook, Gmail and Thunderbird export them.</summary>
public sealed class ContactTableTests
{
    private static readonly ContactFileReader Reader = new(new ContactCardEditor());
    private static readonly ContactCardParser Parser = new();

    [Fact]
    public void Outlook_com_names_every_column_in_English()
    {
        var contact = Assert.Single(Read(
            "First Name,Middle Name,Last Name,Title,Suffix,E-mail Address,E-mail 2 Address,Home Phone,Business Phone,Mobile Phone,Business Fax,Job Title,Department,Company,Business Street,Business City,Business State,Business Postal Code,Business Country/Region,Home Street,Web Page,Birthday,Notes\r\n"
            + "Ann,B.,\"Harbour, Jr.\",Dr.,PhD,ann@example.org,ann@home.example,1,2,3,4,Pilot,Boats,\"Ropes \"\"&\"\" Co\",\"Pier 1\r\nGate 2\",Hamburg,HH,20457,Germany,Home 5,example.org,5/17/1990,\"Line one\r\nLine two\"\r\n"));
        Assert.Equal(("Ann Harbour, Jr.", "Pilot", "Line one\nLine two"), (contact.DisplayName, contact.JobTitle, contact.Note));
        Assert.Equal(("Harbour, Jr.", "Ann", "B.", "Dr.", "PhD"), (contact.Name!.Family?.Replace("\\", "", StringComparison.Ordinal), contact.Name.Given, contact.Name.Additional, contact.Name.Prefix, contact.Name.Suffix));
        Assert.Equal([("ann@example.org", true), ("ann@home.example", false)], contact.Emails.Select(email => (email.Address, email.IsPreferred)));
        Assert.Equal([("3", PhoneKind.Mobile, ContactValueUse.Other), ("1", PhoneKind.Voice, ContactValueUse.Home), ("2", PhoneKind.Voice, ContactValueUse.Work), ("4", PhoneKind.Fax, ContactValueUse.Work)],
            contact.Phones.Select(phone => (phone.Number, phone.Kind, phone.Use)));
        Assert.Equal(("Ropes \"&\" Co", "Boats"), (contact.Organization!.Name, Assert.Single(contact.Organization.Units)));
        Assert.Equal([("Home 5", null, ContactValueUse.Home), ("Pier 1\nGate 2", "Hamburg", ContactValueUse.Work)], contact.Addresses.Select(address => (address.Street, address.City, address.Use)));
        Assert.Equal((new ContactBirthday(1990, 5, 17), "example.org"), (contact.Birthday, Assert.Single(contact.WebAddresses).Address));
    }

    [Fact]
    public void Outlook_on_a_German_computer_uses_semicolons_dots_and_another_encoding()
    {
        var bytes = Encoding.Latin1.GetBytes("\"Vorname\";\"Nachname\";\"Firma\";\"Straße geschäftlich\";\"Ort geschäftlich\";\"Telefon geschäftlich\";\"E-Mail-Adresse\";\"Geburtstag\"\r\n\"Jörg\";\"Müller\";\"\";\"Kai 1\";\"Köln\";\"0221 1\";\"joerg@example.org\";\"17.5.1990\"\r\n\"\";\"\";\"Hafen GmbH\";\"\";\"\";\"\";\"\";\"0.0.00\"\r\n");
        var contacts = Reader.Read(bytes, ContactCardVersion.V3).Select(Parse).ToList();
        Assert.Equal(["Jörg Müller", "Hafen GmbH"], contacts.Select(contact => contact.DisplayName));
        Assert.Equal(("Kai 1", "Köln", new ContactBirthday(1990, 5, 17)), (contacts[0].Addresses[0].Street, contacts[0].Addresses[0].City, contacts[0].Birthday));
        Assert.Null(contacts[1].Birthday);
    }

    [Fact]
    public void Gmail_counts_its_columns_and_says_what_they_are()
    {
        var contact = Assert.Single(Read(
            "First Name,Last Name,File As,Organization Name,Birthday,Labels,E-mail 1 - Label,E-mail 1 - Value,E-mail 2 - Label,E-mail 2 - Value,Phone 1 - Label,Phone 1 - Value,Phone 2 - Label,Phone 2 - Value,Address 1 - Label,Address 1 - Formatted,Address 1 - Street,Address 1 - City,Address 1 - Postal Code,Website 1 - Value\n"
            + "Ann,Harbour,,,--05-17,* myContacts,* Work,ann@example.org ::: a.harbour@example.org,Home,ann@home.example,Mobile,1,Work Fax,2,Home,\"Pier 1\nHamburg\",Pier 1,Hamburg,20457,https://example.org\n"));
        Assert.Equal([("ann@example.org", ContactValueUse.Work), ("a.harbour@example.org", ContactValueUse.Work), ("ann@home.example", ContactValueUse.Home)], contact.Emails.Select(email => (email.Address, email.Use)));
        Assert.Equal([("1", PhoneKind.Mobile), ("2", PhoneKind.Fax)], contact.Phones.Select(phone => (phone.Number, phone.Kind)));
        Assert.Equal(("Pier 1", "20457", ContactValueUse.Home), (contact.Addresses[0].Street, contact.Addresses[0].PostalCode, contact.Addresses[0].Use));
        Assert.Equal(new ContactBirthday(null, 5, 17), contact.Birthday);
    }

    [Fact]
    public void Thunderbird_has_three_columns_for_a_birthday()
    {
        var contact = Assert.Single(Read("First Name,Last Name,Display Name,Primary Email,Work Phone,Birth Year,Birth Month,Birth Day\n,,The harbour,harbour@example.org,1,1990,5,17\n"));
        Assert.Equal(("The harbour", new ContactBirthday(1990, 5, 17)), (contact.DisplayName, contact.Birthday));
    }

    [Theory]
    [InlineData("4/5/1980", "13/5/1980", 5, 4)]
    [InlineData("4/5/1980", "5/13/1980", 4, 5)]
    [InlineData("4/5/1980", "", 4, 5)]
    public void One_clear_date_decides_how_the_others_are_meant(string date, string other, int month, int day) =>
        Assert.Equal(new ContactBirthday(1980, month, day), Read($"First Name,Birthday\nAnn,{date}\nBen,{other}\n")[0].Birthday);

    [Fact]
    public void The_same_file_brings_the_same_people_and_nobody_twice()
    {
        const string Table = "Name,E-mail Address\nAnn,ann@example.org\nAnn,ann@example.org\n\n,\nBen,\n";
        var first = Reader.Read(Encoding.UTF8.GetBytes(Table), ContactCardVersion.V4);
        Assert.Equal(2, first.Count);
        Assert.Equal(first.Select(item => (item.Uid, item.Name)), Reader.Read(Encoding.UTF8.GetBytes("sep=,\r\n" + Table), ContactCardVersion.V4).Select(item => (item.Uid, item.Name)));
    }

    [Theory]
    [InlineData("Date,Amount\n2026-01-01,5\n")]
    [InlineData("Name\nAnn\n")]
    [InlineData("First Name,Last Name\n")]
    [InlineData("Just a text, with a comma")]
    [InlineData("")]
    public void What_is_no_table_of_contacts_is_refused(string text) =>
        Assert.Equal(ProviderErrorKind.Rejected, Assert.Throws<ProviderException>(() => Read(text)).Kind);

    private static List<Contact> Read(string text) => [.. Reader.Read(Encoding.UTF8.GetBytes(text), ContactCardVersion.V3).Select(Parse)];

    private static Contact Parse(ContactFileItem item) => Parser.Parse(item.Raw, ParseLimits.Stored).Contact!;
}
