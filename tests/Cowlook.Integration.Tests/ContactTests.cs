using System.Net;
using Cowlook.Contracts;
using Cowlook.Server.Services.Groupware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

public sealed class ContactTests(CowlookServer server)
{
    private const string Picture = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static readonly string[] Names = ["Zoe Adler", "Émile Zola", "Ben Carter", "Bea Curie", "42 Taxi"];
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_contact_is_created_changed_and_deleted_at_the_server()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var request = new ContactCreateRequest(Guid.CreateVersion7(), null, new(new("Ada", "Lovelace", Prefix: "Lady"), Emails: [new("ada@example.org", "work"), new("ada@home.example", "home", IsPreferred: true)],
            Phones: [new("+44 20 1234", "mobile", "work")], Company: "Engines Ltd", Department: "Analysis", JobTitle: "Programmer", Notes: "First of all"));
        var created = await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("Lady Ada Lovelace", "Lovelace, Ada", "ada@home.example", "+44 20 1234", "Engines Ltd"),
            (created.Summary.DisplayName, created.Summary.SortName, created.Summary.Email, created.Summary.Phone, created.Summary.Company));
        Assert.Equal(("Analysis", "First of all", "mobile"), (created.Department, created.Notes, created.Phones.Single().Kind));

        var changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(new("Ada", "Byron"), Company: "", Phones: []), Contract.ContactChangeRequest, Contract.ContactDetail, created.Summary.Etag);
        Assert.Equal(("Ada Byron", null, "Analysis", null, 2), (changed.Summary.DisplayName, changed.Company, changed.Department, changed.Summary.Phone, changed.Emails.Count));
        using (var stale = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(Notes: "x"), Contract.ContactChangeRequest, created.Summary.Etag))
        {
            Assert.Equal("Ada Byron", (await stale.AssertProblemAsync(412, ProblemCodes.StateMismatch)).Current!.Contact!.Summary.DisplayName);
        }

        // A name that somebody chose stays when the company changes.
        changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(DisplayName: "Countess", Company: "Engines"), Contract.ContactChangeRequest, Contract.ContactDetail);
        changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(Company: "Machines"), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(("Countess", "Machines"), (changed.Summary.DisplayName, changed.Company));

        // A company has no first name, and its entry follows the person who is added later.
        var company = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(Company: "Harbour Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("Harbour Ltd", "Harbour Ltd", null), (company.Summary.DisplayName, company.Summary.SortName, company.Name));
        company = await client.SendAsync("PATCH", $"contacts/{company.Summary.ContactId}", new(new("Ann", "Pier")), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(("Ann Pier", "Harbour Ltd"), (company.Summary.DisplayName, company.Company));

        await client.DeleteAsync($"contacts/{request.Id}");
        using var gone = await client.Browser.GetAsync($"api/v1/contacts/{request.Id}", _token);
        await gone.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task The_list_is_searched_and_read_in_pages_with_letters_to_jump_to()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var user = client.User.Address;
        await CalendarSamples.CreateBookAsync(user, "people");
        foreach (var (index, name) in Names.Index())
        {
            await DavServer.Current.PutAsync(user, $"{user}/people/{index}.vcf", CalendarSamples.Contact($"uid-{index}", name, $"EMAIL:{name.Split(' ')[0].ToLowerInvariant().Replace('é', 'e')}@example.org", "TEL:+49 30 123456"), "text/vcard; charset=utf-8");
        }

        await client.SynchronizeAsync();
        var all = await QueryAsync(new());
        Assert.Equal(["Zoe Adler", "Ben Carter", "Bea Curie", "42 Taxi", "Émile Zola"], all.Items.Select(contact => contact.DisplayName));
        Assert.Equal(new Dictionary<string, int> { ["A"] = 0, ["C"] = 1, ["T"] = 3, ["Z"] = 4 }, all.Letters);
        Assert.Equal(5, all.Total);
        var page = await QueryAsync(new(Position: 1, Limit: 2));
        Assert.Equal(["Ben Carter", "Bea Curie"], page.Items.Select(contact => contact.DisplayName));
        Assert.Equal(["Émile Zola"], (await QueryAsync(new(Text: "emile"))).Items.Select(contact => contact.DisplayName));
        Assert.Equal(["Ben Carter"], (await QueryAsync(new(Text: "BEN@example cart"))).Items.Select(contact => contact.DisplayName));
        Assert.Equal(5, (await QueryAsync(new(Text: "4930123"))).Total);
        Assert.Empty((await QueryAsync(new(Kind: "list"))).Items);

        // The mail side asks this service while somebody types a recipient.
        var suggested = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<IContactSuggestions>().SuggestAsync(client.User.Scope, "be", 10, _token));
        Assert.Equal([("Bea Curie", "bea@example.org", 3), ("Ben Carter", "ben@example.org", 3)], suggested.Select(item => (item.Name, item.Address!, item.Rank)));
        suggested = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<IContactSuggestions>().SuggestAsync(client.User.Scope, "cart", 10, _token));
        Assert.Equal([("Ben Carter", 2)], suggested.Select(item => (item.Name, item.Rank)));

        Task<ContactWindow> QueryAsync(ContactQuery query) => client.SendAsync("POST", "contacts/query", query, Contract.ContactQuery, Contract.ContactWindow);
    }

    [Fact]
    public async Task A_picture_is_shown_and_removed_and_other_things_are_not_taken_for_one()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var user = client.User.Address;
        await CalendarSamples.CreateBookAsync(user, "people");
        await DavServer.Current.PutAsync(user, $"{user}/people/a.vcf", CalendarSamples.Contact("a", "With Picture", $"PHOTO;ENCODING=b;TYPE=PNG:{Picture}"), "text/vcard; charset=utf-8");
        await DavServer.Current.PutAsync(user, $"{user}/people/b.vcf", CalendarSamples.Contact("b", "With Script", $"PHOTO;ENCODING=b;TYPE=PNG:{Convert.ToBase64String("<script>alert(1)</script>"u8)}"), "text/vcard; charset=utf-8");
        await client.SynchronizeAsync();
        var items = (await client.SendAsync("POST", "contacts/query", new(), Contract.ContactQuery, Contract.ContactWindow)).Items;
        using var plain = client.User.OpenBrowser(server, withApiHeaders: false);
        using (var picture = await plain.GetAsync($"api/v1/contacts/{IdOf("With Picture")}/photo", _token))
        {
            Assert.Equal((HttpStatusCode.OK, "image/png"), (picture.StatusCode, picture.Content.Headers.ContentType?.MediaType));
        }

        using (var script = await plain.GetAsync($"api/v1/contacts/{IdOf("With Script")}/photo", _token))
        {
            Assert.Equal(HttpStatusCode.NotFound, script.StatusCode);
        }

        var changed = await client.SendAsync("PATCH", $"contacts/{IdOf("With Picture")}", new(RemovePhoto: true), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.False(changed.Summary.HasPhoto);
        Assert.Contains("X-PHONE:keep", await DavServer.Current.GetAsync(user, $"{user}/people/a.vcf"));

        Guid IdOf(string name) => items.Single(contact => contact.DisplayName == name).ContactId;
    }
}
