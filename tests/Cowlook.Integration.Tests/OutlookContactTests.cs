using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Contact folders of Outlook.com as address books (architecture/13, 0), against a stand-in that follows the documentation.</summary>
public sealed class OutlookContactTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private const string Picture = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task Contacts_come_are_changed_in_part_and_go()
    {
        server.Graph.AddContact(_other, new() { ["displayName"] = "Ada Lovelace", ["givenName"] = "Ada", ["surname"] = "Lovelace", ["spouseName"] = "William", ["companyName"] = "Engines; Ltd", ["birthday"] = "1815-12-10T11:59:00Z",
            ["emailAddresses"] = new JsonArray(new JsonObject { ["name"] = "Ada", ["address"] = "ada@example.org" }), ["businessPhones"] = new JsonArray("+44 20 1234"), ["mobilePhone"] = "+44 77 1" });
        server.Graph.AddContact(_other, new() { ["displayName"] = "Ben" });
        server.Graph.AddContact(_other, new() { ["displayName"] = "Cleo" });
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var book = await ReadBookAsync(client, account, "Contacts", contacts: 3);
        Assert.Equal((true, false, false, false), (book.CanWrite, book.CanRename, book.CanDelete, book.CanShare));

        var ada = await FindAsync(client, book, "Ada Lovelace");
        Assert.Equal(("Engines; Ltd", "ada@example.org", new ContactBirthday(12, 10, 1815)), (ada.Company, ada.Summary.Email, ada.Birthday));
        Assert.Equal([("+44 20 1234", "work"), ("+44 77 1", null)], ada.Phones.Select(phone => (phone.Number, phone.Use == "other" ? null : phone.Use)));

        // Only what is different is sent, and the name comes along, because the service would make one of its own.
        var changed = await client.SendAsync("PATCH", $"contacts/{ada.Summary.ContactId}", new(JobTitle: "Countess"), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal("Countess", changed.JobTitle);
        Assert.Equal(["PATCH contacts jobTitle,displayName"], account.TakeChanges());
        Assert.Equal("William", (string?)server.Graph.FindContact(_other, "Ada Lovelace")!["spouseName"]);

        // Somebody else changes it a moment before.
        server.Graph.FindContact(_other, "Ada Lovelace")!["changeKey"] = "changed by a phone";
        server.Graph.FindContact(_other, "Ada Lovelace")!["nickName"] = "The enchantress";
        changed = await client.SendAsync("PATCH", $"contacts/{ada.Summary.ContactId}", new(Notes: "Numbers"), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(("The enchantress", "Numbers", "Countess"), (changed.Nickname, changed.Notes, changed.JobTitle));

        await client.DeleteAsync($"contacts/{ada.Summary.ContactId}");
        Assert.Null(server.Graph.FindContact(_other, "Ada Lovelace"));
    }

    [Fact]
    public async Task What_the_service_has_no_place_for_goes_into_the_notes()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var book = await ReadBookAsync(client, account, "Contacts");
        var request = new ContactCreateRequest(Guid.CreateVersion7(), book.Id, new(new("Dana", "Okafor"), Emails: [new("1@x.example"), new("2@x.example"), new("3@x.example"), new("4@x.example")],
            Phones: [new("11", "voice", "home"), new("22", "fax", "work"), new("33", "mobile")], Birthday: new(5, 3), Notes: "Met in Hamburg"));
        var made = await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("Met in Hamburg\nE-mail: 4@x.example\nFax: 22", 3, 2), (made.Notes, made.Emails.Count, made.Phones.Count));
        Assert.Equal(new ContactBirthday(5, 3), made.Birthday);
        Assert.Equal("1604-05-03T00:00:00Z", (string?)server.Graph.FindContact(_other, "Dana Okafor")!["birthday"]);

        // Sent once more after a lost answer, she is there once.
        await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail);
        await account.SynchronizeAsync();
        Assert.Single((await QueryAsync(client, book)).Items);
    }

    [Fact]
    public async Task Somebody_from_the_own_address_book_moves_there_with_the_picture_and_back()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var book = await ReadBookAsync(client, account, "Contacts");
        var own = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.First(item => item.AccountId != book.AccountId);
        var made = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), own.Id, new(new("Ada", "Lovelace"), Emails: [new("ada@example.org", "work")], Photo: Convert.FromBase64String(Picture),
            Addresses: [new("Quay 1", "20457", "Hamburg", null, "Germany", Use: "home")])), Contract.ContactCreateRequest, Contract.ContactDetail);
        await MoveAsync(made.Summary.ContactId, book.Id);
        Assert.Equal("image/png", (string?)server.Graph.FindContact(_other, "Ada Lovelace")!["picture"]);
        var there = await FindAsync(client, book, "Ada Lovelace");
        Assert.Equal(("Hamburg", "home"), (Assert.Single(there.Addresses!).City, there.Addresses![0].Use));

        await MoveAsync(there.Summary.ContactId, own.Id);
        Assert.Null(server.Graph.FindContact(_other, "Ada Lovelace"));
        Assert.Equal("ada@example.org", (await FindAsync(client, own, "Ada Lovelace")).Summary.Email);

        async Task MoveAsync(Guid contact, Guid target)
        {
            using var moved = await client.SendAsync("POST", $"contacts/{contact}/actions/move-contact", new(target, Guid.CreateVersion7()), Contract.ContactMoveRequest);
            Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Folders_are_address_books_and_lists_are_not_possible()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        await ReadBookAsync(client, account, "Contacts");
        var made = await client.SendAsync("POST", "address-books", new(Guid.CreateVersion7(), account.Scope.AccountId.Value, "Friends"), Contract.AddressBookCreateRequest, Contract.AddressBookSummary);
        Assert.Equal(("Friends", true, true), (made.Name, made.CanRename, made.CanDelete));
        await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), made.Id, new(new("Eve", "Marin"))), Contract.ContactCreateRequest, Contract.ContactDetail);
        using var refused = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), made.Id, new(DisplayName: "Team", Members: [new("Eve", "eve@example.org")])), Contract.ContactCreateRequest);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        await client.DeleteAsync($"address-books/{made.Id}");
        Assert.Contains("DELETE contactFolders", account.TakeChanges());
    }

    private static async Task<AddressBookSummary> ReadBookAsync(GroupwareClient client, OutlookAccount account, string name, int contacts = 0)
    {
        AddressBookSummary? book = null;
        await OutlookAccount.EventuallyAsync(async () => (book = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items
            .FirstOrDefault(book => book.AccountId == account.Scope.AccountId.Value && book.Name == name && book is { IsLoaded: true } && book.ContactCount >= contacts)) is not null);
        return book!;
    }

    private static Task<ContactWindow> QueryAsync(GroupwareClient client, AddressBookSummary book) => client.SendAsync("POST", "contacts/query", new ContactQuery([book.Id]), Contract.ContactQuery, Contract.ContactWindow);

    private static async Task<ContactDetail> FindAsync(GroupwareClient client, AddressBookSummary book, string name) =>
        await client.GetAsync($"contacts/{(await QueryAsync(client, book)).Items.Single(contact => contact.DisplayName == name).ContactId}", Contract.ContactDetail);
}
