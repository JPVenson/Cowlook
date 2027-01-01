using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;
using IFilterProviderFactory = Cowlook.Core.Rules.IFilterProviderFactory;

namespace Cowlook.Integration.Tests;

/// <summary>Rules, automatic replies and forwarding from the API to the mail server and back (architecture/08).</summary>
public sealed class RuleTests(CowlookServer server)
{
    private const string SogoScript = "require [\"fileinto\", \"vacation\"];\r\n# redirect nothing\r\nvacation :days 1 \"Old reply\";\r\n";

    private static readonly string[] Scopes = ["to", "cc", "toOrCc", "notTo", "only"];
    private static readonly string[] TextConditions =
    [
        RuleConditionTypes.Subject, RuleConditionTypes.SubjectOrBody, RuleConditionTypes.Body, RuleConditionTypes.SenderAddress,
        RuleConditionTypes.RecipientAddress
    ];

    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_first_rule_creates_the_filter_and_follows_its_folder()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var empty = await GetAsync(browser, account);
        Assert.Equal((RuleStates.Empty, "none", 0), (empty.Backend.State, empty.ScriptRevision, empty.Items.Count));
        Assert.Contains(RuleConditionTypes.SubjectOrBody, empty.Abilities.Conditions);

        var folder = await CreateFolderAsync(browser, account, "Newsletter – Größe");
        var saved = await SaveAsync(browser, empty, [Rule("News", folder.Id) with { Exceptions = [new(RuleConditionTypes.Subject, Values: ["urgent"])] }]);
        Assert.Equal((RuleStates.Managed, "cowlook"), (saved.Backend.State, saved.Backend.ActiveScriptName));
        Assert.NotNull(saved.Items[0].Id);
        Assert.Equal([RuleActionTypes.MarkAsRead, RuleActionTypes.MoveToFolder], saved.Items[0].Actions.Select(action => action.Type));

        await ReceiveAsync(user, "first");
        await ReceiveAsync(user, "urgent");
        Assert.Equal("INBOX: urgent unread|Newsletter – Größe: first read", await ListAsync(user));

        using (var renamed = await browser.PatchAsJsonAsync($"api/v1/folders/{folder.Id}", new("Reading"), Contract.FolderChangeRequest, _token))
        {
            renamed.EnsureSuccessStatusCode();
        }

        await WaitAsync(async () => (await MailServer.Current.GetScriptAsync(user.Address, "cowlook")).Contains("fileinto \"Reading\"", StringComparison.Ordinal));
        await ReceiveAsync(user, "second");
        Assert.Equal("INBOX: urgent unread|Reading: first read|Reading: second read", await ListAsync(user));
        var followed = await GetAsync(browser, account);
        Assert.Equal(("Reading", saved.Items[0].Id), (followed.Items[0].Actions[1].FolderPath, followed.Items[0].Id));

        // Following a folder is no change of the person, so there is still nothing to go back to.
        Assert.False(followed.HasPreviousVersion);

        using (var deleted = await browser.DeleteAsync($"api/v1/folders/{folder.Id}", _token))
        {
            deleted.EnsureSuccessStatusCode();
        }

        Assert.Equal(["missing-folder"], (await GetAsync(browser, account, refresh: true)).Items[0].Warnings);
        Assert.Contains("fileinto \"Reading\"", await MailServer.Current.GetScriptAsync(user.Address, "cowlook"));
    }

    /// <summary>A category is a keyword at the mail server. So it does not matter to a rule what the category is called, and whether it is still in the list.</summary>
    [Fact]
    public async Task A_rule_gives_new_mail_a_category()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var folder = await CreateFolderAsync(browser, account, "Trips");
        var empty = await GetAsync(browser, account);
        Assert.Contains(RuleActionTypes.Categorize, empty.Abilities.Actions);
        await SaveCategoriesAsync(new Category("travel", "Travel", "#123456"));
        var saved = await SaveAsync(browser, empty, [Rule("Trips", folder.Id) with { Actions = [new(RuleActionTypes.MoveToFolder, folder.Id), new(RuleActionTypes.Categorize, Category: "Travel"), new(RuleActionTypes.Categorize, Category: "$label1")] }]);
        Assert.Equal(["travel", "$label1", null], saved.Items[0].Actions.Select(action => action.Category));
        Assert.Equal(["travel", "$label1"], await ReceiveAsync("first"));

        // Renamed, and then deleted: the rule goes on as it is, and so do the labels of the messages.
        await SaveCategoriesAsync(new Category("travel", "On the road", "#123456"));
        Assert.Equal(["travel", "$label1"], await ReceiveAsync("second"));
        await SaveCategoriesAsync(new Category("other", "Other", "#123456"));
        Assert.Equal(["travel", "$label1"], await ReceiveAsync("third"));
        var read = await GetAsync(browser, account, refresh: true);
        Assert.Equal((RuleStates.Managed, 0), (read.Backend.State, read.Items[0].Warnings!.Count));
        Assert.Equal(saved.Items[0].Actions, read.Items[0].Actions);
        await RefuseAsync(browser, read, [read.Items[0] with { Actions = [new(RuleActionTypes.Categorize, Category: "two words")] }], 400, ProblemCodes.ValidationFailed);

        async Task SaveCategoriesAsync(Category category)
        {
            using var response = await browser.PutAsJsonAsync("api/v1/categories", new([category]), Contract.CategoryList, _token);
            response.EnsureSuccessStatusCode();
        }

        async Task<IReadOnlyList<string>> ReceiveAsync(string subject)
        {
            await RuleTests.ReceiveAsync(user, subject);
            using var client = await MailServer.Current.OpenAsync(user.Address);
            var trips = await client.GetFolderAsync("Trips", _token);
            await trips.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
            var found = await trips.SearchAsync(MailKit.Search.SearchQuery.SubjectContains(subject), _token);
            return [.. (await trips.FetchAsync(found, new MailKit.FetchRequest(MailKit.MessageSummaryItems.Flags), _token)).Single().Keywords.OrderDescending(StringComparer.Ordinal)];
        }
    }

    /// <summary>The filter of the mail server decides about new mail and cowlook about old mail. Both have to come to the same result.</summary>
    [Fact]
    public async Task A_rule_finds_in_old_mail_what_the_filter_finds_in_new_mail()
    {
        RuleCondition[] conditions =
        [
            new(RuleConditionTypes.From, Addresses: ["ANN@example.org"]),
            new(RuleConditionTypes.To, Addresses: ["cat@example.org"]),
            new(RuleConditionTypes.SenderAddress, Values: ["example.net"]),
            new(RuleConditionTypes.RecipientAddress, Values: ["cat@", "dora"]),
            new(RuleConditionTypes.Subject, Values: ["harbour", "größe"]),
            new(RuleConditionTypes.SubjectOrBody, Values: ["crane"]),
            new(RuleConditionTypes.Body, Values: ["crane is", "nothing"]),
            new(RuleConditionTypes.Header, Values: ["ye"], Name: "X-Test"),
            new(RuleConditionTypes.HasAttachment),
            new(RuleConditionTypes.Size, MinBytes: 3000, MaxBytes: 60_000),
            .. Scopes.Select(scope => new RuleCondition(RuleConditionTypes.RecipientIsMe, Scope: scope))
        ];
        await Task.WhenAll(conditions.Select(async condition =>
        {
            var (user, browser, account) = await OpenAsync();
            using var _ = browser;
            var rule = (await SaveAsync(browser, await GetAsync(browser, account), [new("Read", true, "all", [condition], [], [new(RuleActionTypes.MarkAsRead)], StopProcessing: true)])).Items[0];
            foreach (var letter in Letters(user.Address))
            {
                await MailServer.Current.ReceiveAsync(user.Address, letter);
            }

            await user.SynchronizeAsync(server);
            var folders = (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;
            var inbox = folders.Single(folder => folder.Role == "inbox");
            using var listed = await browser.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([inbox.Id])), Contract.MessageQuery, _token);
            var messages = (await listed.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items.Select(row => row.Message).ToList();
            Assert.Equal(6, messages.Count);
            var filtered = messages.Where(message => !message.IsUnread).ToList();
            Assert.InRange(filtered.Count, 1, 5);

            using var asked = await browser.PostAsJsonAsync($"api/v1/accounts/{account}/rules/actions/match", new(rule.Id!.Value, inbox.Id), Contract.RuleMatchRequest, _token);
            var matches = (await asked.Content.ReadFromJsonAsync(Contract.RuleMatches, _token))!;
            Assert.True(filtered.Select(message => message.Id).ToHashSet().SetEquals(matches.MessageIds),
                $"{condition.Type} {condition.Scope}: the filter took {string.Join(", ", filtered.Select(message => message.Subject))}, and cowlook "
                + string.Join(", ", messages.Where(message => matches.MessageIds.Contains(message.Id)).Select(message => message.Subject)));
            Assert.Equal((6, filtered.Count, true), (matches.Examined, matches.Matched, matches.IsComplete));
        }));

        static IEnumerable<MimeMessage> Letters(string me)
        {
            yield return Letter("Harbour project", "bob@example.net", [me], [], new TextPart("plain") { Text = "The crane is ready" });
            yield return Letter("Re: HARBOUR", "Ann Berg <ann@example.org>", ["other@example.org"], [me, "cat@example.org"], new TextPart("html") { Text = "<p>The <b>crane</b> is old</p>" });
            var file = new MimePart("application", "pdf") { Content = new MimeContent(new MemoryStream(new byte[4000])), ContentDisposition = new ContentDisposition(ContentDisposition.Attachment), ContentTransferEncoding = ContentEncoding.Base64, FileName = "plan.pdf" };
            yield return Letter("With a file", "joann@example.org", [me, "dora@example.org"], [], new Multipart("mixed") { new TextPart("plain") { Text = "See the file" }, file });
            var marked = Letter("Größe", "bob@example.net", ["Cat <cat@example.org>"], [], new TextPart("plain") { Text = "Der Crane is hier: größer", ContentTransferEncoding = ContentEncoding.Base64 });
            marked.Headers.Add("X-Test", "yes");
            yield return marked;
            yield return Letter("Nobody named", "carl@example.net", [], [], new TextPart("plain") { Text = "A blind copy" });
            yield return Letter("Crane", "Ann <ann@example.org>", [me], [], new TextPart("plain") { Text = "Nothing in the text" });
        }

        static MimeMessage Letter(string subject, string from, string[] to, string[] cc, MimeEntity body)
        {
            var letter = new MimeMessage { Subject = subject, Body = body, MessageId = $"{Guid.NewGuid():N}@example.org" };
            letter.From.Add(MailboxAddress.Parse(from));
            letter.To.AddRange(to.Select(MailboxAddress.Parse));
            letter.Cc.AddRange(cc.Select(MailboxAddress.Parse));
            return letter;
        }
    }

    [Fact]
    public async Task Every_condition_and_action_comes_back_as_it_was_sent()
    {
        var (_, browser, account) = await OpenAsync();
        using var _ = browser;
        var folder = await CreateFolderAsync(browser, account, "Target");
        var current = await GetAsync(browser, account);
        RuleCondition[] conditions =
        [
            new(RuleConditionTypes.From, Addresses: ["a@example.org", "b@example.org"]),
            new(RuleConditionTypes.To, Addresses: ["c@example.org"]),
            .. Scopes.Select(scope => new RuleCondition(RuleConditionTypes.RecipientIsMe, Scope: scope)),
            .. TextConditions.Select(type => new RuleCondition(type, Values: ["one", "zwei \"${x}\" \\ 😀"])),
            new(RuleConditionTypes.Header, Values: ["yes"], Name: "X-Test"),
            new(RuleConditionTypes.HasAttachment),
            new(RuleConditionTypes.Size, MinBytes: 1024, MaxBytes: 4096)
        ];
        RuleAction[][] actions =
        [
            [new(RuleActionTypes.MarkAsRead), new(RuleActionTypes.Flag), new(RuleActionTypes.Categorize, Category: "$label2"), new(RuleActionTypes.Categorize, Category: "my_label-1"), new(RuleActionTypes.CopyToFolder, folder.Id), new(RuleActionTypes.RedirectTo, Recipients: ["d@example.org"]), new(RuleActionTypes.MoveToFolder, folder.Id)],
            [new(RuleActionTypes.Delete)],
            [new(RuleActionTypes.MarkAsJunk)]
        ];
        RuleEntry[] rules =
        [
            new("All conditions", true, "any", conditions, conditions, actions[0], StopProcessing: false),
            new("Everything", true, "all", [new(RuleConditionTypes.All)], [], actions[1], StopProcessing: true),
            new("Off", false, "all", [new(RuleConditionTypes.All)], [], actions[2], StopProcessing: true)
        ];
        await SaveAsync(browser, current, rules);
        var read = await GetAsync(browser, account, refresh: true);
        Assert.Equal(rules.Select(Describe), read.Items.Select(Describe));
        Assert.Equal(("d@example.org", "rule", read.Items[0].Id), (read.RedirectTargets[0].Address, read.RedirectTargets[0].Source, read.RedirectTargets[0].ItemId));

        // The order is what was sent, and what is not sent any more is gone.
        var changed = await SaveAsync(browser, read, [read.Items[2], read.Items[0]]);
        Assert.Equal([read.Items[2].Id, read.Items[0].Id], changed.Items.Select(rule => rule.Id));

        // One step back, and once more to undo that.
        Assert.True(changed.HasPreviousVersion);
        var restored = await PostAsync(browser, changed, Routes.RuleRestore);
        Assert.Equal(["All conditions", "Everything", "Off"], restored.Items.Select(rule => rule.Name));
        Assert.Equal(["Off", "All conditions"], (await PostAsync(browser, restored, Routes.RuleRestore)).Items.Select(rule => rule.Name));

        static string Describe(RuleEntry rule) => System.Text.Json.JsonSerializer.Serialize(rule with
        {
            Id = null, Warnings = null, Actions = [.. rule.Actions.Select(action => action with { FolderPath = null })]
        });
    }

    [Fact]
    public async Task Mistakes_are_reported_at_the_member_they_are_in()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var current = await GetAsync(browser, account);
        var problem = await RefuseAsync(browser, current,
        [
            Rule("Good", null) with { Actions = [new(RuleActionTypes.Delete)] },
            new(" ", true, "all", [new(RuleConditionTypes.From, Addresses: ["a@example.org", "nobody"]), new(RuleConditionTypes.Subject)], [],
                [new(RuleActionTypes.MoveToFolder, Guid.NewGuid()), new(RuleActionTypes.RedirectTo, Recipients: [user.Address])], StopProcessing: true)
        ], 400, ProblemCodes.ValidationFailed);
        Assert.Equal(
        [
            "/items/1/actions/0/folderId folder-not-found", "/items/1/actions/1/recipients/0 own-address",
            "/items/1/conditions/0/addresses/1 invalid-address", "/items/1/conditions/1/values required", "/items/1/name required"
        ], problem.Errors!.Select(error => $"{error.Pointer} {error.Code}").Order(StringComparer.Ordinal));
        Assert.Contains("/items/0/conditions/0/type", (await RefuseAsync(
            browser, current, [Rule("Unknown", null) with { Conditions = [new("telepathy")] }], 400, ProblemCodes.ValidationFailed)).Pointers());

        foreach (var (body, member) in new[]
        {
            ("""{"items":[null]}""", "/items"),
            ("""{"items":[{"name":"A","enabled":true,"match":"all","conditions":[null],"exceptions":[],"actions":[],"stopProcessing":true}]}""", "/items/0/conditions"),
            ("""{"items":[{"name":"A","enabled":true,"match":"all","conditions":[{"type":"from","addresses":[null]}],"exceptions":[],"actions":[{"type":"delete"}],"stopProcessing":true}]}""",
                "/items/0/conditions/0/addresses")
        })
        {
            using var hollow = await PutAsync(browser, account, Routes.Rules, current.Etag, HttpAssertions.Json(body));
            Assert.Equal([member], (await hollow.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        using var withoutVersion = await browser.PutAsJsonAsync(
            $"api/v1/accounts/{account}/rules", new([]), Contract.RuleSetUpdate, _token);
        await withoutVersion.AssertProblemAsync(428, ProblemCodes.PreconditionRequired);
        Assert.Equal(RuleStates.Empty, (await GetAsync(browser, account, refresh: true)).Backend.State);
    }

    [Fact]
    public async Task Nothing_changes_in_the_filters_of_another_program_before_somebody_has_agreed()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", SogoScript);
        var foreign = await GetAsync(browser, account, refresh: true);
        Assert.Equal((RuleStates.ForeignActive, "sogo"), (foreign.Backend.State, foreign.Backend.ActiveScriptName));
        var script = await browser.GetFromJsonAsync($"api/v1/accounts/{account}/rules/script", Contract.RuleScript, _token);
        Assert.Equal((SogoScript, "vacation redirect"), (script!.Text, string.Join(' ', script.Findings)));

        var refused = await RefuseAsync(browser, foreign, [Rule("New", null) with { Actions = [new(RuleActionTypes.Delete)] }], 409, ProblemCodes.RulesForeignScript);
        Assert.Equal(RuleStates.ForeignActive, refused.State);

        // The other program has saved something since the person looked.
        await MailServer.Current.PutScriptAsync(user.Address, "sogo", SogoScript + "# new\r\n");
        using (var late = await TakeOverAsync(browser, foreign, null))
        {
            await late.AssertProblemAsync(412, ProblemCodes.StateMismatch);
        }

        foreign = await GetAsync(browser, account);
        var taken = await ReadAsync(await TakeOverAsync(browser, foreign, null));
        Assert.Equal((RuleStates.Managed, "sogo", true), (taken.Backend.State, taken.PreviousScript!.Name, taken.PreviousScript.IsIncluded));
        Assert.Equal(SogoScript + "# new\r\n", (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/rules/script?which=previous", Contract.RuleScript, _token))!.Text);
        Assert.Equal(["rules.previous-included sogo vacation redirect"], await ReadAuditAsync(user));

        // Two replies would make the mail server send none.
        var reply = (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/auto-reply", Contract.AutomaticReplyDocument, _token))!;
        var away = new AutomaticReplyUpdate("alwaysEnabled", Text: "Away");
        using (var both = await PutAsync(browser, account, Routes.AutomaticReply, reply.Etag, JsonContent.Create(away, Contract.AutomaticReplyUpdate)))
        {
            Assert.Equal("two-replies", (await both.AssertProblemAsync(409, ProblemCodes.Conflict)).Reason);
        }

        using (var one = await PutAsync(browser, account, Routes.AutomaticReply, reply.Etag, JsonContent.Create(away with { IncludePrevious = false }, Contract.AutomaticReplyUpdate)))
        {
            Assert.Equal("active", (await one.Content.ReadFromJsonAsync(Contract.AutomaticReplyDocument, _token))!.Status);
        }

        taken = await GetAsync(browser, account);
        Assert.False(taken.PreviousScript!.IsIncluded);

        var released = await PostAsync(browser, taken, Routes.RuleRelease);
        Assert.Equal((RuleStates.ManagedInactive, "sogo"), (released.Backend.State, released.Backend.ActiveScriptName));
        var again = await ReadAsync(await TakeOverAsync(browser, released, includePrevious: false));
        Assert.Equal((RuleStates.Managed, false), (again.Backend.State, again.PreviousScript!.IsIncluded));
    }

    [Fact]
    public async Task A_change_by_another_program_is_noticed_and_can_be_undone()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var saved = await SaveAsync(browser, await GetAsync(browser, account), [Rule("Mine", null) with { Actions = [new(RuleActionTypes.Delete)] }]);
        var script = await MailServer.Current.GetScriptAsync(user.Address, "cowlook");
        await MailServer.Current.PutScriptAsync(user.Address, "cowlook", script + "redirect \"thief@example.org\";\r\n");

        // This server has not looked again, so it learns it from the mail server while it wants to write.
        await RefuseAsync(browser, saved, [], 412, ProblemCodes.StateMismatch);
        var spoiled = await GetAsync(browser, account);
        Assert.Equal((RuleStates.ModifiedExternally, 0), (spoiled.Backend.State, spoiled.Items.Count));
        Assert.Equal(RuleStates.ModifiedExternally, (await RefuseAsync(browser, spoiled, [], 409, ProblemCodes.RulesForeignScript)).State);

        var restored = await PostAsync(browser, spoiled, Routes.RuleRestore);
        Assert.Equal((RuleStates.Managed, "Mine"), (restored.Backend.State, Assert.Single(restored.Items).Name));
        Assert.Equal(script, await MailServer.Current.GetScriptAsync(user.Address, "cowlook"));
    }

    [Fact]
    public async Task Each_document_has_its_own_version_and_announces_its_own_changes()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var rules = await GetAsync(browser, account);
        var reply = (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/auto-reply", Contract.AutomaticReplyDocument, _token))!;
        var before = await StatesAsync();
        var saved = await SaveAsync(browser, rules, [Rule("Mine", null) with { Actions = [new(RuleActionTypes.Delete)] }]);
        saved = await SaveAsync(browser, saved, [saved.Items[0] with { Name = "Ours" }]);
        var between = await StatesAsync();
        Assert.NotEqual(before[StateTypes.Rules], between[StateTypes.Rules]);

        // The rule was saved after the form was opened, and the form still fits.
        var (start, end) = (DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(3));
        using (var written = await PutAsync(browser, account, Routes.AutomaticReply, reply.Etag,
            JsonContent.Create(new AutomaticReplyUpdate("scheduled", start, end, "Away", "Hello", ExternalText: "Good day", ReplyIntervalDays: 3), Contract.AutomaticReplyUpdate)))
        {
            var answer = (await written.Content.ReadFromJsonAsync(Contract.AutomaticReplyDocument, _token))!;
            Assert.Equal(("scheduled", "Away", "Hello", "Good day", 3), (answer.Status, answer.Subject, answer.Text, answer.ExternalText, answer.ReplyIntervalDays));
            Assert.Equal(end.ToUnixTimeSeconds(), answer.End!.Value.ToUnixTimeSeconds());
        }

        var after = await StatesAsync();
        Assert.Equal(between[StateTypes.Rules], after[StateTypes.Rules]);
        Assert.NotEqual(between[StateTypes.MailboxSettings], after[StateTypes.MailboxSettings]);
        var period = (await SaveAsync(browser, saved, [])).AutomaticReply!;
        Assert.Equal((false, true, false), (period.Includes(DateTimeOffset.UtcNow), period.Includes(start.AddDays(1)), period.Includes(end.AddMinutes(1))));
        using (var stale = await PutAsync(browser, account, Routes.AutomaticReply, reply.Etag, JsonContent.Create(new AutomaticReplyUpdate("disabled"), Contract.AutomaticReplyUpdate)))
        {
            Assert.NotEqual(reply.Etag, (await stale.AssertProblemAsync(412, ProblemCodes.StateMismatch)).CurrentEtag);
        }

        async Task<IReadOnlyDictionary<string, string>> StatesAsync() =>
            (await browser.GetFromJsonAsync("api/v1/states", Contract.StateVector, _token))!.Accounts[account];
    }

    [Fact]
    public async Task A_formatted_reply_is_cleaned_and_leaves_as_text_and_html()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var written = await PutReplyAsync(new("alwaysEnabled", Text: "ignored", ExternalText: "Outside",
            Html: "<div>I am <b onclick=\"x()\">away</b><script>x()</script><img src=\"https://example.org/a.png\"></div><ul><li>Gr\u00fc\u00dfe</li></ul>"));
        Assert.Equal(("<div>I am <b>away</b></div><ul><li>Gr\u00fc\u00dfe</li></ul>", "Outside", null), (written.Html, written.ExternalText, written.ExternalHtml));
        Assert.StartsWith("I am away\n", written.Text!, StringComparison.Ordinal);
        Assert.DoesNotContain('<', written.Text!);

        var script = (await MailServer.Current.GetScriptAsync(user.Address, "cowlook"))!.ReplaceLineEndings("\r\n");
        Assert.DoesNotContain("onclick", script, StringComparison.Ordinal);
        var entity = script[(script.IndexOf(":mime text:\r\n", StringComparison.Ordinal) + 13)..];
        using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(entity[..entity.IndexOf("\r\n.\r\n", StringComparison.Ordinal)]));
        var message = await MimeKit.MimeMessage.LoadAsync(stream, _token);
        Assert.Equal("multipart/alternative", message.Body!.ContentType.MimeType);
        Assert.Equal(written.Text, message.TextBody!.ReplaceLineEndings("\n").TrimEnd());
        Assert.Contains(written.Html!, message.HtmlBody, StringComparison.Ordinal);
        Assert.Equal(RuleStates.Managed, (await GetAsync(browser, account)).Backend.State);

        // Without formatting the script is the one cowlook has always written.
        written = await PutReplyAsync(new("alwaysEnabled", Text: "I am away"));
        Assert.Equal(("I am away", null), (written.Text, written.Html));
        script = (await MailServer.Current.GetScriptAsync(user.Address, "cowlook"))!;
        Assert.Contains("# cowlook:script {\"v\":1}", script, StringComparison.Ordinal);
        Assert.DoesNotContain("html", script, StringComparison.OrdinalIgnoreCase);

        async Task<AutomaticReplyDocument> PutReplyAsync(AutomaticReplyUpdate update)
        {
            using var answer = await PutAsync(browser, account, Routes.AutomaticReply, "*", JsonContent.Create(update, Contract.AutomaticReplyUpdate));
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            return (await answer.Content.ReadFromJsonAsync(Contract.AutomaticReplyDocument, _token))!;
        }
    }

    [Fact]
    public async Task Every_new_target_is_written_down_whoever_has_set_it()
    {
        var (user, browser, account) = await OpenAsync();
        using var _ = browser;
        var forwarding = (await browser.GetFromJsonAsync($"api/v1/accounts/{account}/forwarding", Contract.ForwardingDocument, _token))!;
        using (var own = await PutAsync(browser, account, Routes.Forwarding, forwarding.Etag, JsonContent.Create(new ForwardingUpdate(true, [user.Address]), Contract.ForwardingUpdate)))
        {
            Assert.Equal(["/addresses/0"], (await own.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        using (var written = await PutAsync(browser, account, Routes.Forwarding, forwarding.Etag, JsonContent.Create(new ForwardingUpdate(true, ["a@example.org"], KeepCopy: false), Contract.ForwardingUpdate)))
        {
            Assert.True((await written.Content.ReadFromJsonAsync(Contract.ForwardingDocument, _token)) is { Enabled: true, KeepCopy: false, Addresses: ["a@example.org"] });
        }

        Assert.Equal("a@example.org", Assert.Single((await GetAsync(browser, account)).RedirectTargets).Address);
        Assert.Equal(["rules.redirect-added forwarding a@example.org"], await ReadAuditAsync(user));

        // A second cowlook, or a restored store: the script is genuine, but this server has not written it.
        var script = await MailServer.Current.GetScriptAsync(user.Address, "cowlook");
        var (other, otherBrowser, otherAccount) = await OpenAsync();
        using var _2 = otherBrowser;
        await MailServer.Current.PutScriptAsync(other.Address, "cowlook", script);
        Assert.Equal(RuleStates.Managed, (await GetAsync(otherBrowser, otherAccount, refresh: true)).Backend.State);
        Assert.Equal(["rules.redirect-added external forwarding a@example.org"], await ReadAuditAsync(other));

        // It was made for another mailbox, and is brought up to date at once.
        Assert.Contains(other.Address, await MailServer.Current.GetScriptAsync(other.Address, "cowlook"));
    }

    [Fact]
    public async Task The_operator_can_limit_where_mail_is_sent_on_to()
    {
        await using var strict = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:BackEnds:mailcow:Rules:AllowedRedirectDomains:0", "Partner.example"));
        var user = await TestUser.SignInAsync(strict);
        using var browser = user.OpenBrowser(strict);
        var account = user.Account.AccountId.Value;
        var problem = await RefuseAsync(browser, await GetAsync(browser, account),
            [Rule("On", null) with { Actions = [new(RuleActionTypes.RedirectTo, Recipients: ["a@partner.example", "b@example.test", "c@example.org"])] }], 422, ProblemCodes.PolicyViolation);
        Assert.Equal(["/items/0/actions/0/recipients/2"], problem.Pointers());
        Assert.Equal(["partner.example"], (await GetAsync(browser, account)).Abilities.AllowedRedirectDomains!);
    }

    [Fact]
    public async Task A_mail_server_that_does_not_answer_leaves_the_last_known_rules()
    {
        var providers = new FlakyFilters(server.Services.GetRequiredService<IFilterProviderFactory>());
        await using var another = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => services.AddSingleton<IFilterProviderFactory>(providers)));
        var user = await TestUser.SignInAsync(another);
        using var browser = user.OpenBrowser(another);
        var account = user.Account.AccountId.Value;

        providers.IsDown = true;
        using (var nothing = await browser.GetAsync($"api/v1/accounts/{account}/rules", _token))
        {
            await nothing.AssertProblemAsync(503, ProblemCodes.ProviderUnreachable);
        }

        providers.IsDown = false;
        var saved = await SaveAsync(browser, await GetAsync(browser, account), [Rule("Mine", null) with { Actions = [new(RuleActionTypes.Delete)] }]);
        providers.IsDown = true;
        var stale = await GetAsync(browser, account, refresh: true);
        Assert.Equal((true, RuleStates.Unavailable, "Mine"), (stale.IsStale, stale.Backend.State, Assert.Single(stale.Items).Name));
        await RefuseAsync(browser, saved, [], 503, ProblemCodes.ProviderUnreachable);

        providers.IsDown = false;
        Assert.Equal((false, RuleStates.Managed), (await GetAsync(browser, account)) is var back ? (back.IsStale, back.Backend.State) : default);
    }

    private static RuleEntry Rule(string name, Guid? folder) => new(name, true, "all", [new(RuleConditionTypes.From, Addresses: ["ben@example.org"])], [],
        [new(RuleActionTypes.MoveToFolder, folder), new(RuleActionTypes.MarkAsRead)], StopProcessing: true);

    private static Task ReceiveAsync(TestUser user, string subject) =>
        MailServer.Current.ReceiveAsync(user.Address, MailServer.Letter(subject, to: user.Address));

    private static async Task WaitAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < 100, "It has not happened in time.");
            await Task.Delay(100);
        }
    }

    private async Task<(TestUser User, HttpClient Browser, Guid Account)> OpenAsync()
    {
        var user = await TestUser.SignInAsync(server);
        return (user, user.OpenBrowser(server), user.Account.AccountId.Value);
    }

    private async Task<FolderSummary> CreateFolderAsync(HttpClient browser, Guid account, string name)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/folders", new(account, null, name), Contract.FolderCreateRequest, _token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(Contract.FolderSummary, _token))!;
    }

    private async Task<RuleSetDocument> GetAsync(HttpClient browser, Guid account, bool refresh = false) =>
        await ReadAsync(await browser.SendPatientlyAsync(() => new(HttpMethod.Get, $"api/v1/accounts/{account}/rules?refresh={(refresh ? "true" : "false")}")));

    private async Task<RuleSetDocument> ReadAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            var document = (await response.Content.ReadFromJsonAsync(Contract.RuleSetDocument, _token))!;
            Assert.Equal(document.Etag, response.Headers.ETag?.ToString());
            return document;
        }
    }

    private async Task<HttpResponseMessage> PutAsync(HttpClient browser, Guid account, string route, string etag, HttpContent body)
    {
        var json = await body.ReadAsStringAsync(_token);
        return await browser.SendPatientlyAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/accounts/{account}/{route}") { Content = HttpAssertions.Json(json) };
            request.Headers.TryAddWithoutValidation("If-Match", etag);
            return request;
        });
    }

    private async Task<RuleSetDocument> SaveAsync(HttpClient browser, RuleSetDocument seen, IReadOnlyList<RuleEntry> items) =>
        await ReadAsync(await PutAsync(browser, seen.AccountId, Routes.Rules, seen.Etag, JsonContent.Create(new(items), Contract.RuleSetUpdate)));

    private async Task<Problem> RefuseAsync(HttpClient browser, RuleSetDocument seen, IReadOnlyList<RuleEntry> items, int status, string code)
    {
        using var response = await PutAsync(browser, seen.AccountId, Routes.Rules, seen.Etag, JsonContent.Create(new(items), Contract.RuleSetUpdate));
        return await response.AssertProblemAsync(status, code);
    }

    private async Task<RuleSetDocument> PostAsync(HttpClient browser, RuleSetDocument seen, string route)
    {
        return await ReadAsync(await browser.SendPatientlyAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"api/v1/accounts/{seen.AccountId}/{route}");
            request.Headers.TryAddWithoutValidation("If-Match", seen.Etag);
            return request;
        }));
    }

    private Task<HttpResponseMessage> TakeOverAsync(HttpClient browser, RuleSetDocument seen, bool? includePrevious) =>
        browser.PostAsJsonAsync($"api/v1/accounts/{seen.AccountId}/{Routes.RuleTakeOver}", new(seen.ScriptRevision, includePrevious), Contract.TakeOverRequest, _token);

    /// <summary>All messages of a mailbox as another mail program sees them.</summary>
    private async Task<string> ListAsync(TestUser user)
    {
        using var client = await MailServer.Current.OpenAsync(user.Address);
        var lines = new List<string>();
        foreach (var folder in await client.GetFoldersAsync(client.PersonalNamespaces[0], cancellationToken: _token))
        {
            await folder.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
            foreach (var message in await folder.FetchAsync(0, -1, new MailKit.FetchRequest(MailKit.MessageSummaryItems.Envelope | MailKit.MessageSummaryItems.Flags), _token))
            {
                lines.Add($"{folder.FullName}: {message.Envelope!.Subject} {(message.Flags!.Value.HasFlag(MailKit.MessageFlags.Seen) ? "read" : "unread")}");
            }
        }

        return string.Join('|', lines.Order(StringComparer.Ordinal));
    }

    /// <summary>What the audit log says about the rules of a person, without the hash of the previous script.</summary>
    private Task<string[]> ReadAuditAsync(TestUser user) => server.Services.InScopeAsync(null, async services =>
    {
        var id = user.Scope.PrincipalId.Value;
        var lines = await services.GetRequiredService<CowlookDbContext>().AuditEvents
            .Where(row => row.PrincipalId == id && row.Name.StartsWith("rules.")).OrderBy(row => row.Id).ToArrayAsync(_token);
        return lines.Select(row => string.Join(' ', new[] { row.Name, row.Reason }.Concat((row.Detail ?? "").Split(' ')
            .Where(word => !word.StartsWith("sha256:", StringComparison.Ordinal))).Where(word => !string.IsNullOrEmpty(word)))).ToArray();
    });
}
