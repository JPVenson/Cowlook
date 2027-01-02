using System.Net.Http.Json;
using System.Text.Json;
using Cowlook.Contracts;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What somebody has set up in SOGo goes on in cowlook: filters, reply, forwarding and signatures.</summary>
public sealed class SogoImportTests(CowlookServer server)
{
    /// <summary>In the form SOGo 5 writes, without what sends mail.</summary>
    private const string Script = """
        require ["mailbox","fileinto","imap4flags","body"];
        if anyof (header :contains "subject" "Rechnung", address :is "from" "billing@shop.example") {
            fileinto :create "Bills";
            stop;
        }
        if allof (address :contains "from" "@firma.example", not header :contains "subject" "Newsletter", not header :contains "List-Id" "firma") {
            addflag "\\Flagged";
            addflag "$label2";
            addflag "Projekt_A";
            keep;
        }
        if allof (size :over 4K, address :contains ["to", "cc"] "verteiler") {
            fileinto :create "Größe & Maß";
        }
        if allof (header :matches "subject" "*Gewinn*") {
            discard;
        }
        if allof (body :text :contains "build passed", not size :under 1K) {
            addflag "\\Seen";
            fileinto :create "Builds";
            fileinto :create "Archive";
            stop;
        }
        if allof (header :contains "subject" "Ruhe") {
            stop;
        }
            fileinto :create "Copies";
            keep;

        """;

    private const string Settings = """
        {"SOGoSieveFilters":[
          {"name":"Invoices","active":1,"match":"all","rules":[{"field":"subject","operator":"contains","value":"Invoice"}],"actions":[{"method":"fileinto","argument":"Bills"},{"method":"stop"}]},
          {"name":"Not now","active":0,"match":"all","rules":[{"field":"subject","operator":"is","value":"Old"}],"actions":[{"method":"discard"}]},
          {"name":"Tickets","active":1,"match":"all","rules":[{"field":"subject","operator":"regex","value":"^T-[0-9]+"}],"actions":[{"method":"discard"}]}],
         "Vacation":{"enabled":1,"autoReplyText":"Away","daysBetweenResponse":"3","startDateEnabled":1,"startDate":1798675200,"endDateEnabled":1,"endDate":4102444800},
         "Forward":{"enabled":1,"forwardAddress":["me@example.net"],"keepCopy":1},
         "SOGoTimeZone":"UTC","SOGoMailUseSignatureOnReply":0,
         "SOGoMailIdentities":[
          {"email":"ADDRESS","fullName":"Sonja Gomez","replyTo":"answers@example.org","signature":"<p onclick=\"alert(1)\"><b>Sonja</b> Gomez <img src=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==\" alt=\"Logo\"><img src=\"data:image/png;base64,bm90aGluZw==\"></p><script>alert(1)</script>"},
          {"email":"nobody@elsewhere.example","fullName":"Info","signature":"Plain <3 text\nsecond line"}]}
        """;

    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    /// <summary>The same letters come twice: while SOGo's script filters them, and when cowlook's rules do.</summary>
    [Fact]
    public async Task The_rules_do_with_every_letter_what_SOGo_has_done()
    {
        var (user, browser, account) = await OpenAsync("Bills", "Größe & Maß", "Builds", "Archive", "Copies");
        using var _ = browser;
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", Script);
        await ReceiveAllAsync(user, "one");
        var before = await ListAsync(user, "one");

        var preview = await PreviewAsync(browser, account);
        Assert.Equal((true, false, 7), (preview.HasFilters, preview.HasSettings, preview.Filters.Count));
        Assert.All(preview.Filters, filter => Assert.True(filter is { Rule: not null, IsKnown: false, Enabled: true }, $"{filter.Name}: {filter.Obstacle} {filter.Detail}"));
        Assert.Equal(["Rechnung → Bills", "@firma.example", "verteiler → Größe & Maß", "Gewinn", "build passed → Builds", "Ruhe", "Copies"], preview.Filters.Select(filter => filter.Name));
        Assert.Equal(["to-trash"], preview.Filters.SelectMany(filter => filter.Notes));
        Assert.Equal(RuleStates.ForeignActive, (await GetRulesAsync(browser, account)).Backend.State);

        var result = await TakeAsync(browser, account, new(preview.Version, TakesFilters: true, []));
        Assert.Equal(new SogoImportResult(7, false, false, 0), result);
        var rules = await GetRulesAsync(browser, account);
        Assert.Equal((RuleStates.Managed, 7, "sogo", false), (rules.Backend.State, rules.Items.Count, rules.PreviousScript!.Name, rules.PreviousScript.IsIncluded));
        await ReceiveAllAsync(user, "two");

        Assert.Contains("INBOX: Hello unread flagged $label2 projekt_a", before);

        // What SOGo threw away is in the trash as well. The last filter keeps every message, and this one too.
        Assert.Contains("INBOX: Gewinn unread", before);
        Assert.Equal(before.Append("Trash: Gewinn unread").Order(StringComparer.Ordinal), await ListAsync(user, "two"));
        Assert.Equal(Script.ReplaceLineEndings("\r\n"), (await MailServer.Current.GetScriptAsync(user.Address, "sogo")).ReplaceLineEndings("\r\n"));
    }

    [Fact]
    public async Task The_settings_bring_names_what_is_switched_off_reply_forwarding_and_signatures()
    {
        var (user, browser, account) = await OpenAsync("Bills");
        using var _ = browser;
        var settings = JsonElement.Parse(Settings.Replace("ADDRESS", user.Address, StringComparison.Ordinal));
        var preview = await PreviewAsync(browser, account, settings);
        Assert.Equal([("Invoices", true, null), ("Not now", false, null), ("Tickets", true, "pattern")], preview.Filters.Select(filter => (filter.Name, filter.Enabled, filter.Obstacle)));
        Assert.Equal((true, new(2026, 12, 30, 23, 0, 0, TimeSpan.Zero), "Away"), (preview.AutomaticReply!.Enabled, preview.AutomaticReply.Start!.Value, preview.AutomaticReply.Text));
        Assert.Equal(["me@example.net"], preview.Forwarding!.Addresses);
        Assert.Equal([(user.Address, true), ("nobody@elsewhere.example", false)], preview.Signatures.Select(signature => (signature.Address, signature.HasPictures)));
        Assert.Equal(("Sonja Gomez Logo", "Plain <3 text\nsecond line"), (preview.Signatures[0].Text, preview.Signatures[1].Text.ReplaceLineEndings("\n")));

        var request = new SogoImportRequest(preview.Version, TakesFilters: true, [.. preview.Signatures.Select(signature => signature.Address)], settings, "Europe/Berlin");
        Assert.Equal(new SogoImportResult(3, true, true, 2), await TakeAsync(browser, account, request));
        var rules = await GetRulesAsync(browser, account);

        // "Invoices" stops, so the forwarding must not get them. It is a rule behind it.
        Assert.Equal([("Invoices", true), ("Not now", false), ("→ me@example.net", true)], rules.Items.Select(rule => (rule.Name, rule.Enabled)));
        Assert.Equal("active", (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/auto-reply", Contract.AutomaticReplyDocument, _token))!.Status);

        var senders = (await browser.GetFromJsonAsync("api/v1/senders", Contract.SenderOptions, _token))!;
        var signature = senders.Signatures.Single(signature => signature.Name == $"SOGo: {user.Address}");
        Assert.Matches("^<p><b>Sonja</b> Gomez <img [^>]*src=\"/api/v1/images/signatures/[0-9a-f-]{36}\"[^>]*>(<img[^>]*>)?</p>$", signature.Html);
        Assert.DoesNotContain("data:", signature.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", signature.Html, StringComparison.Ordinal);
        var sender = senders.Identities.Single(identity => identity.Address == user.Address);
        Assert.Equal((signature.Id, null, "answers@example.org"), (sender.SignatureForNew, sender.SignatureForReply, sender.ReplyTo));
        Assert.Contains("Plain &lt;3 text", senders.Signatures.Single(signature => signature.Name == "SOGo: nobody@elsewhere.example").Html, StringComparison.Ordinal);

        // Once more there is nothing left to do, and nobody gets anything twice.
        preview = await PreviewAsync(browser, account, settings);
        Assert.All(preview.Filters.Where(filter => filter.Rule is not null), filter => Assert.True(filter.IsKnown));
        Assert.All(preview.Signatures, signature => Assert.True(signature.IsKnown));
        Assert.Equal("own", preview.AutomaticReply!.Obstacle);
        Assert.Equal(new SogoImportResult(0, false, false, 0), await TakeAsync(browser, account, request with { Version = preview.Version }));
        Assert.Equal(3, (await GetRulesAsync(browser, account)).Items.Count);
    }

    [Fact]
    public async Task A_signature_from_SOGo_goes_to_its_sender_and_leaves_alone_what_was_chosen()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        using var stored = await browser.PutAsJsonAsync("api/v1/signatures", new(null, account, "Mine", "<p>All of us</p>"), Contract.SignatureRequest, _token);
        var mine = Assert.Single((await stored.Content.ReadFromJsonAsync(Contract.SenderOptions, _token))!.Signatures).Id;
        using var chosen = await browser.PatchAsJsonAsync("api/v1/settings", new(Mail: new(Compose: new(Signatures: [new(account, mine, mine)]))), Contract.ViewSettingsPatch, _token);
        using var without = await browser.PutAsJsonAsync("api/v1/identities", new(null, account, user.Address, SignatureForReply: Signature.None), Contract.IdentityRequest, _token);
        Assert.Equal((true, true), (chosen.IsSuccessStatusCode, without.IsSuccessStatusCode));
        Assert.Contains("All of us", await BeginAsync(), StringComparison.Ordinal);

        var settings = JsonElement.Parse(Settings.Replace("ADDRESS", user.Address, StringComparison.Ordinal).Replace("\"SOGoMailUseSignatureOnReply\":0", "\"SOGoMailUseSignatureOnReply\":1", StringComparison.Ordinal));
        var preview = await PreviewAsync(browser, account, settings);
        Assert.Equal(1, (await TakeAsync(browser, account, new(preview.Version, TakesFilters: false, [user.Address], settings))).Signatures);
        var html = await BeginAsync();
        Assert.Contains("Sonja", html, StringComparison.Ordinal);
        Assert.DoesNotContain("All of us", html, StringComparison.Ordinal);
        var sender = Assert.Single((await browser.GetFromJsonAsync("api/v1/senders", Contract.SenderOptions, _token))!.Identities);
        Assert.Equal(Signature.None, sender.SignatureForReply);

        async Task<string> BeginAsync()
        {
            using var response = await browser.PostAsJsonAsync("api/v1/drafts", new("new"), Contract.DraftSeed, _token);
            return (await response.Content.ReadFromJsonAsync(Contract.Draft, _token))!.Html;
        }
    }

    [Fact]
    public async Task Nothing_is_taken_that_somebody_has_not_seen()
    {
        var (user, browser, account) = await OpenAsync("Bills");
        using var _ = browser;
        var nothing = await PreviewAsync(browser, account);
        Assert.Equal((false, 0), (nothing.HasFilters, nothing.Filters.Count));
        using (var refused = await PostAsync(browser, account, new(nothing.Version, TakesFilters: true, [])))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        await MailServer.Current.PutScriptAsync(user.Address, "sogo", "require [\"fileinto\"];\r\nif allof (header :contains \"subject\" \"a\") {\r\n    fileinto \"Bills\";\r\n}\r\n");
        var preview = await PreviewAsync(browser, account);
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", "require [\"fileinto\"];\r\nif allof (header :contains \"subject\" \"b\") {\r\n    fileinto \"Projekte/Größe & Maß\";\r\n}\r\nif allof (header :regex :comparator \"i;octet\" \"subject\" \"x+\") {\r\n    fileinto \"Never\";\r\n}\r\n".Replace("\"fileinto\"]", "\"fileinto\",\"regex\"]", StringComparison.Ordinal));
        using (var late = await PostAsync(browser, account, new(preview.Version, TakesFilters: true, [])))
        {
            await late.AssertProblemAsync(412, ProblemCodes.StateMismatch);
        }

        preview = await PreviewAsync(browser, account);
        Assert.Equal((2, "new-folder", "Projekte/Größe & Maß", "pattern"), (preview.Filters.Count, Assert.Single(preview.Filters[0].Notes), preview.Filters[0].Rule!.Actions[0].FolderPath, preview.Filters[1].Obstacle));
        Assert.DoesNotContain("Projekte", await NamesAsync());

        // The folder is made with the rule, as SOGo's script would do it, and none for a filter that is not taken over.
        Assert.Equal(1, (await TakeAsync(browser, account, new(preview.Version, TakesFilters: true, []))).Rules);
        Assert.Equal(["Größe & Maß", "Projekte"], (await NamesAsync()).Where(name => name is "Projekte" or "Größe & Maß" or "Never").Order());
        Assert.Empty((await GetRulesAsync(browser, account)).Items[0].Warnings!);
        using var wrong = await browser.PostAsJsonAsync($"api/v1/accounts/{account}/{Routes.SogoImportPreview}", new(JsonElement.Parse("""{"something":1}""")), Contract.SogoImportPreviewRequest, _token);
        await wrong.AssertProblemAsync(400, ProblemCodes.BadRequest);

        async Task<IReadOnlyList<string>> NamesAsync() => [.. (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Select(folder => folder.Name)];
    }

    [Fact]
    public async Task Filters_of_a_third_program_go_on()
    {
        var (user, browser, account) = await OpenAsync("Bills");
        using var _ = browser;
        await MailServer.Current.PutScriptAsync(user.Address, "roundcube", "require [\"fileinto\"];\r\nif header :contains \"subject\" \"cube\" { fileinto \"Bills\"; }\r\n");
        var settings = JsonElement.Parse("""{"SOGoSieveFilters":[{"name":"One","active":1,"match":"all","rules":[{"field":"subject","operator":"contains","value":"one"}],"actions":[{"method":"fileinto","argument":"Bills"}]}]}""");
        await TakeAsync(browser, account, new((await PreviewAsync(browser, account, settings)).Version, TakesFilters: true, [], settings));
        var rules = await GetRulesAsync(browser, account);
        Assert.Equal((RuleStates.Managed, "roundcube", true, "One"), (rules.Backend.State, rules.PreviousScript!.Name, rules.PreviousScript.IsIncluded, Assert.Single(rules.Items).Name));
    }

    /// <summary>SOGo makes its own script active again when somebody saves filters there.</summary>
    [Fact]
    public async Task What_SOGo_has_taken_back_comes_to_the_rules_that_are_here()
    {
        var (user, browser, account) = await OpenAsync("Bills");
        using var _ = browser;
        const string Cube = "require [\"fileinto\"];\r\nif header :contains \"subject\" \"cube\" { fileinto \"Bills\"; }\r\n";
        var settings = JsonElement.Parse("""{"SOGoSieveFilters":[{"name":"One","active":1,"match":"all","rules":[{"field":"subject","operator":"contains","value":"one"}],"actions":[{"method":"fileinto","argument":"Bills"}]}]}""");
        await MailServer.Current.PutScriptAsync(user.Address, "roundcube", Cube);
        await TakeAsync(browser, account, new((await PreviewAsync(browser, account, settings)).Version, TakesFilters: true, [], settings));
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", "require [\"fileinto\"];\r\nif allof (header :contains \"subject\" \"two\") {\r\n    fileinto \"Bills\";\r\n}\r\n");
        Assert.Equal(RuleStates.ManagedInactive, (await GetRulesAsync(browser, account)).Backend.State);

        await TakeAsync(browser, account, new((await PreviewAsync(browser, account)).Version, TakesFilters: true, []));
        var rules = await GetRulesAsync(browser, account);
        Assert.Equal((RuleStates.Managed, "sogo", false), (rules.Backend.State, rules.PreviousScript!.Name, rules.PreviousScript.IsIncluded));
        Assert.Equal(["One", "two → Bills"], rules.Items.Select(rule => rule.Name));

        // And a third program that filters now goes on, also if the one before it was switched off.
        await MailServer.Current.PutScriptAsync(user.Address, "roundcube", Cube);
        await TakeAsync(browser, account, new((await PreviewAsync(browser, account, settings)).Version, TakesFilters: true, [], settings));
        rules = await GetRulesAsync(browser, account);
        Assert.Equal((RuleStates.Managed, "roundcube", true, 2), (rules.Backend.State, rules.PreviousScript!.Name, rules.PreviousScript.IsIncluded, rules.Items.Count));
    }

    /// <summary>A filter can put mail into the mailbox of a colleague. cowlook must neither lose it nor try to make such a folder.</summary>
    [Theory]
    [InlineData("full")]
    [InlineData("editor")]
    [InlineData("none")]
    public async Task A_filter_into_the_mailbox_of_somebody_else_does_not_stop_the_others(string access)
    {
        // To deliver there is a right of its own, which somebody who may only edit does not have. Without it the message stays in the inbox.
        var mayDeliver = access == "full";
        var (user, browser, account) = await OpenAsync();
        var (owner, ownerBrowser, _) = await OpenAsync();
        using var first = browser;
        using var second = ownerBrowser;
        if (access != "none")
        {
            var inbox = (await ownerBrowser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Single(folder => folder.Role == "inbox");
            using var shared = await ownerBrowser.PutAsJsonAsync($"api/v1/folders/{inbox.Id}/shares", new(user.Address, mayDeliver ? FolderRightNames.All : FolderRightNames.Editor), Contract.FolderShareRequest, _token);
            Assert.True(shared.IsSuccessStatusCode, await shared.Content.ReadAsStringAsync(_token));

            // The connection is older than the share, so Dovecot tells it only when somebody looks for news.
            using var refreshed = await browser.PostAsync($"api/v1/accounts/{account}/actions/sync", null, _token);
            for (var attempt = 0; attempt < 100 && !(await SharedAsync()).Any(); attempt++)
            {
                await Task.Delay(100, _token);
            }
        }

        await MailServer.Current.PutScriptAsync(user.Address, "sogo", $$"""
            require ["fileinto","imap4flags"];
            if allof (address :matches "to" "webmaster@example.org") {
                fileinto "INBOX/DMARC";
                addflag "\\Seen";
            }
            if anyof (address :is "from" "info_nas@example.org", address :is "from" "nas@example.org") {
                fileinto "Shared/{{owner.Address}}/INBOX";
            }
            if allof (address :contains "from" "linkedin.example") {
                fileinto "INBOX/LinkedIn";
            }
            """);
        var preview = await PreviewAsync(browser, account);
        Assert.Equal(mayDeliver ? null : $"Shared/{owner.Address}/INBOX", preview.Filters[1].Detail);
        Assert.Equal([null, mayDeliver ? null : "foreign-folder", null], preview.Filters.Select(filter => filter.Obstacle));
        var result = await TakeAsync(browser, account, new(preview.Version, TakesFilters: true, []));
        Assert.Equal(mayDeliver ? 3 : 2, result.Rules);

        await MailServer.Current.ReceiveAsync(user.Address, MailServer.Letter("Disk full", "Hello", "nas@example.org", user.Address));
        await MailServer.Current.ReceiveAsync(user.Address, MailServer.Letter("A new contact", "Hello", "news@linkedin.example", user.Address));
        Assert.Equal((mayDeliver ? 1 : 0, mayDeliver ? 0 : 1, 1), (await MailServer.Current.CountAsync(owner.Address, "INBOX"), await MailServer.Current.CountAsync(user.Address, "INBOX"), await MailServer.Current.CountAsync(user.Address, "INBOX/LinkedIn")));

        // The page of the rules offers such a folder only if that works.
        Assert.Equal(access == "none" ? [] : [mayDeliver], (await SharedAsync()).Select(folder => folder.CanDeliver));

        async Task<IEnumerable<FolderSummary>> SharedAsync() =>
            (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Where(folder => folder is { IsShared: true, IsSelectable: true });
    }

    [Fact]
    public async Task A_folder_the_mail_server_refuses_is_named_and_SOGo_goes_on()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var name = new string('x', 300);
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", $$"""
            require ["fileinto"];
            if allof (address :is "from" "nas@example.org") {
                fileinto "{{name}}";
            }
            """);
        using var response = await PostAsync(browser, account, new((await PreviewAsync(browser, account)).Version, TakesFilters: true, []));
        Assert.StartsWith($"{name}: ", (await response.AssertProblemAsync(422, ProblemCodes.ProviderRefused)).Detail, StringComparison.Ordinal);
        Assert.Equal((RuleStates.ForeignActive, 0), (await GetRulesAsync(browser, account)) is var rules ? (rules.Backend.State, rules.Items.Count) : default);
    }

    private static async Task ReceiveAllAsync(TestUser user, string round)
    {
        MimeMessage[] letters =
        [
            Letter("Rechnung 1"), Letter("From the shop", "billing@shop.example"), Letter("Hello", "boss@firma.example"), Letter("Newsletter", "boss@firma.example"),
            Letter("Large", to: "verteiler@example.org", text: new('x', 6000)), Letter("Small", to: "verteiler@example.org"), Letter("Gewinn"), Letter("CI", text: $"The build passed. {new string('y', 1500)}"),
            Letter("CI small", text: "The build passed"), Letter("Ruhe bitte"), Letter("Anything")
        ];
        foreach (var letter in letters)
        {
            await MailServer.Current.ReceiveAsync(user.Address, letter);
        }

        MimeMessage Letter(string subject, string from = "ben@example.org", string? to = null, string text = "Hello")
        {
            var letter = MailServer.Letter(subject, text, from, to ?? user.Address);
            letter.Headers.Add("X-Round", round);
            return letter;
        }
    }

    /// <summary>Where the letters of a round are, as another mail program sees them.</summary>
    private async Task<IReadOnlyList<string>> ListAsync(TestUser user, string round)
    {
        using var client = await MailServer.Current.OpenAsync(user.Address);
        var lines = new List<string>();
        foreach (var folder in await client.GetFoldersAsync(client.PersonalNamespaces[0], cancellationToken: _token))
        {
            await folder.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
            var found = await folder.SearchAsync(MailKit.Search.SearchQuery.HeaderContains("X-Round", round), _token);
            lines.AddRange((await folder.FetchAsync(found, new MailKit.FetchRequest(MailKit.MessageSummaryItems.Envelope | MailKit.MessageSummaryItems.Flags), _token))
                .Select(message => $"{folder.FullName}: {message.Envelope!.Subject} {(message.Flags!.Value.HasFlag(MailKit.MessageFlags.Seen) ? "read" : "unread")}{(message.Flags.Value.HasFlag(MailKit.MessageFlags.Flagged) ? " flagged" : "")}{string.Concat(message.Keywords.Select(keyword => $" {keyword.ToLowerInvariant()}").Order(StringComparer.Ordinal))}"));
        }

        return [.. lines.Order(StringComparer.Ordinal)];
    }

    private async Task<(TestUser User, HttpClient Browser, Guid Account)> OpenAsync(params string[] folders)
    {
        var user = await TestUser.SignInAsync(server);
        var browser = user.OpenBrowser(server);
        foreach (var name in folders)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/folders", new(user.Account.AccountId.Value, null, name), Contract.FolderCreateRequest, _token);
            Assert.True(response.IsSuccessStatusCode || name == "Archive", $"{name}: {response.StatusCode}");
        }

        return (user, browser, user.Account.AccountId.Value);
    }

    private async Task<SogoImport> PreviewAsync(HttpClient browser, Guid account, JsonElement? settings = null)
    {
        using var response = await browser.PostAsJsonAsync($"api/v1/accounts/{account}/{Routes.SogoImportPreview}", new(settings, "Europe/Berlin"), Contract.SogoImportPreviewRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.SogoImport, _token))!;
    }

    private Task<HttpResponseMessage> PostAsync(HttpClient browser, Guid account, SogoImportRequest request) =>
        browser.PostAsJsonAsync($"api/v1/accounts/{account}/{Routes.SogoImport}", request, Contract.SogoImportRequest, _token);

    private async Task<SogoImportResult> TakeAsync(HttpClient browser, Guid account, SogoImportRequest request)
    {
        using var response = await PostAsync(browser, account, request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.SogoImportResult, _token))!;
    }

    private async Task<RuleSetDocument> GetRulesAsync(HttpClient browser, Guid account) => (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/rules?refresh=true", Contract.RuleSetDocument, _token))!;
}
