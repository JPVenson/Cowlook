using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav;
using Cowlook.Providers.Graph;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Contacts of Microsoft Graph as cards and back (architecture/13, 0).</summary>
public sealed class GraphContactTests
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddCowlookDav([]).BuildServiceProvider();
    private static readonly IContactCardParser Parser = Services.GetRequiredService<IContactCardParser>();

    private const string Full = """
        {
          "id": "AAMkAGI2=", "changeKey": "EQAAABYA", "displayName": "Pavel; Bansky, Dr", "givenName": "Pavel", "surname": "Bansky", "middleName": "J.", "title": "Dr", "generation": "II", "nickName": "Pasha",
          "emailAddresses": [ { "name": "Pavel Bansky", "address": "pavelb@contoso.example" }, { "address": "pavel@home.example" } ], "homePhones": [ "+1 111" ], "businessPhones": [ "+1 732 555 0102", "+1 222" ], "mobilePhone": "+1 333",
          "homeAddress": {}, "businessAddress": { "street": "Quay 1\r\nDoor, B", "city": "Hamburg", "state": "HH", "countryOrRegion": "Germany", "postalCode": "20457" }, "otherAddress": { "city": "Paris" },
          "birthday": "1974-07-22T11:59:00Z", "companyName": "Fabrikam", "department": "Design; Print", "jobTitle": "Manager", "businessHomePage": "https://contoso.example/p", "personalNotes": "Likes tea\r\n",
          "categories": [ "Friends" ], "lastModifiedDateTime": "2026-12-01T08:00:00Z"
        }
        """;

    [Fact]
    public void Everything_a_card_can_say_is_read_and_nothing_is_sent_back()
    {
        var contact = Read(Json(Full));
        Assert.Equal(("Pavel; Bansky, Dr", new ContactName("Bansky", "Pavel", "J.", "Dr", "II"), "Pasha", "Manager", "Likes tea"), (contact.DisplayName, contact.Name, contact.Nickname, contact.JobTitle, contact.Note));
        Assert.Equal([("pavelb@contoso.example", true), ("pavel@home.example", false)], contact.Emails.Select(email => (email.Address, email.IsPreferred)));
        Assert.Equal([("+1 111", PhoneKind.Voice, ContactValueUse.Home), ("+1 732 555 0102", PhoneKind.Voice, ContactValueUse.Work), ("+1 222", PhoneKind.Voice, ContactValueUse.Work), ("+1 333", PhoneKind.Mobile, ContactValueUse.Other)],
            contact.Phones.Select(phone => (phone.Number, phone.Kind, phone.Use)));
        Assert.Equal([("Quay 1\nDoor, B", "Hamburg", ContactValueUse.Work), (null, "Paris", ContactValueUse.Other)], contact.Addresses.Select(address => (address.Street, address.City, address.Use)));
        Assert.Equal((new ContactBirthday(1974, 7, 22), "Fabrikam", "https://contoso.example/p"), (contact.Birthday, contact.Organization!.Name, contact.WebAddresses.Single().Address));
        Assert.Equal(["Design; Print"], contact.Organization.Units);
        Assert.Equal(["Friends"], contact.Categories);
        Assert.Empty(CardWriter.Compare(contact, contact));
    }

    [Theory]
    [InlineData("""{ "id": "1", "givenName": "Ann" }""", "Ann")]
    [InlineData("""{ "id": "1", "companyName": "Harbour" }""", "Harbour")]
    [InlineData("""{ "id": "1", "displayName": " ", "emailAddresses": [ { "address": "ann@example.org" } ] }""", "ann@example.org")]
    [InlineData("""{ "id": "1" }""", "?")]
    public void Whoever_has_no_name_is_shown_by_something_else(string item, string expected) => Assert.Equal(expected, Read(Json(item)).DisplayName);

    [Fact]
    public void A_birthday_can_do_without_its_year()
    {
        var contact = Read(Json("""{ "id": "1", "displayName": "Ann", "birthday": "1604-02-29T00:00:00Z" }"""));
        Assert.Equal(new ContactBirthday(null, 2, 29), contact.Birthday);
        Assert.Equal("1604-02-29T00:00:00Z", (string?)CardWriter.Write(contact)["birthday"]);
    }

    [Fact]
    public void What_has_no_place_stands_in_the_notes_and_only_what_differs_is_sent()
    {
        var before = Read(Json(Full));
        var after = before with
        {
            Phones = [.. before.Phones, new("+1 444", PhoneKind.Fax), new("+1 555", PhoneKind.Mobile), new("+1 666", PhoneKind.Voice, ContactValueUse.Work)],
            Addresses = [.. before.Addresses, new("Second 2", null, "Bergen", null, null, Use: ContactValueUse.Work)],
            WebAddresses = [.. before.WebAddresses, new("https://second.example")]
        };
        var patch = CardWriter.Compare(before, after);
        Assert.Equal(["homePhones", "personalNotes", "displayName"], patch.Select(member => member.Key));
        Assert.Equal("Likes tea\nFax: +1 444\nPhone: +1 666\nAddress: Second 2, Bergen\nWeb: https://second.example", (string?)patch["personalNotes"]);
        Assert.Equal(["+1 111", "+1 555"], ((JsonArray)patch["homePhones"]!).Select(number => (string?)number));

        patch = CardWriter.Compare(before, before with { Organization = null, Emails = [], Birthday = null });
        Assert.Equal(["emailAddresses", "birthday", "companyName", "department", "displayName"], patch.Select(member => member.Key));
        Assert.Equal((0, null, null), (((JsonArray)patch["emailAddresses"]!).Count, patch["birthday"], patch["companyName"]));
    }

    private static Contact Read(JsonObject item) => Parser.Parse(CardReader.Read(item), ParseLimits.Stored).Contact!;

    private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text)!;
}
