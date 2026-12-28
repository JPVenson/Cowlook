using Cowlook.Core.Rules;
using MailKit;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Xunit;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>Every condition and every action on delivered messages. Nothing but the user's script runs here.</summary>
public sealed class LightServerTests(LightServer server) : ServerTests(server), IClassFixture<LightServer>
{
    private readonly LightServer _server = server;

    [Theory]
    [MemberData(nameof(Conditions))]
    public async Task A_condition_applies_to_what_it_describes_and_to_nothing_else(string name)
    {
        var (condition, matching, other) = Cases[name];
        await SaveAsync(Accounts.Rule(name, condition, new MoveToFolderAction(Accounts.Archive)));
        Assert.Equal("Archive", Assert.Single(await DeliverAsync(matching)).Folder);
        Assert.Equal("INBOX", Assert.Single(await DeliverAsync(other)).Folder);
    }

    public static TheoryData<string> Conditions => [.. Cases.Keys];

    private static Dictionary<string, (RuleCondition Condition, Action<MimeMessage> Matching, Action<MimeMessage> Other)> Cases { get; } = new()
    {
        ["from"] = (new FromCondition(["News@example.org"]), m => From(m, "NEWS@Example.ORG"), m => From(m, "other-news@example.org")),
        ["to in Cc"] = (new ToCondition(["team@example.org"]), m => m.Cc.Add(Address("team@example.org")), m => m.Bcc.Add(Address("team@example.org"))),
        ["subject with umlaut"] = (new SubjectCondition(["zzz", "GRöße"]), m => m.Subject += " Größe 5", m => m.Subject += " Groesse 5"),
        ["subject is literal"] = (new SubjectCondition(["100% *?\"\\ ${1} ${cl_d}{x}"]), m => m.Subject += " 100% *?\"\\ ${1} ${cl_d}{x}!", m => m.Subject += " 100% ab\"\\  $"),
        ["sender address"] = (new SenderAddressCondition(["@news."]), m => From(m, "a@NEWS.example.org"), m => From(m, "a@example.org")),
        ["recipient address"] = (new RecipientAddressCondition(["team-"]), m => m.Cc.Add(Address("team-x@example.org")), _ => { }),
        ["attachment"] = (new HasAttachmentCondition(), m => Attach(m, ContentDisposition.Attachment), m => Attach(m, ContentDisposition.Inline)),
        ["size at least"] = (new SizeCondition(MinBytes: 20_000), m => Text(m, new string('x', 30_000)), _ => { }),
        ["size at most"] = (new SizeCondition(MaxBytes: 20_000), _ => { }, m => Text(m, new string('x', 30_000))),
        ["me in To"] = (new RecipientIsMeCondition(RecipientScope.To), _ => { }, m => MoveToCc(m)),
        ["me in To with a tag"] = (new RecipientIsMeCondition(RecipientScope.To), m => To(m, "alice+shop@example.test"), m => To(m, "malice+shop@example.test")),
        ["me in Cc"] = (new RecipientIsMeCondition(RecipientScope.Cc), m => MoveToCc(m), _ => { }),
        ["me in To or Cc"] = (new RecipientIsMeCondition(RecipientScope.ToOrCc), m => MoveToCc(m), m => To(m, "list@example.org")),
        ["me not in To"] = (new RecipientIsMeCondition(RecipientScope.NotTo), m => MoveToCc(m), _ => { }),
        ["only me"] = (new RecipientIsMeCondition(RecipientScope.Only), _ => { }, m => m.Cc.Add(Address("team@example.org"))),
        ["body"] = (new BodyCondition(["Käse"]), m => Text(m, "Brot und Käse"), m => m.Subject += " Käse"),
        ["subject or body"] = (new SubjectOrBodyCondition(["Käse"]), m => m.Subject += " Käse", _ => { }),
        ["header"] = (new HeaderCondition("X-Project", ["apollo"]), m => m.Headers.Add("X-Project", "Apollo 11"), m => m.Headers.Add("X-Other", "Apollo 11")),
    };

    // Not on mailcow: it locks out an address after a few failed logins, and with it everybody on this machine.
    [Fact]
    public async Task A_wrong_password_is_an_error_of_its_own()
    {
        var account = _server.Account with { GetCredentialAsync = _ => ValueTask.FromResult(new FilterCredential(_server.User, "wrong-on-purpose")) };
        var provider = new SieveFilterProviderFactory(TimeProvider.System, NullLogger<SieveFilterProvider>.Instance)
            .Create(account).Rules;
        var exception = await Assert.ThrowsAsync<FilterException>(() => provider.ReadAsync(Accounts.ContextOf(_server), Token));
        Assert.Equal(FilterError.AuthenticationDenied, exception.Error);
        Assert.DoesNotContain("wrong-on-purpose", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exceptions_and_any_combine_as_the_editor_says()
    {
        await SaveAsync(Accounts.Rule("r", new AllMessagesCondition(), new MoveToFolderAction(Accounts.Archive)) with
        {
            Match = RuleMatch.Any,
            Conditions = [new SubjectCondition(["red"]), new SubjectCondition(["blue"])],
            Exceptions = [new SubjectCondition(["dark"]), new HasAttachmentCondition()]
        });
        Assert.Equal("Archive", Assert.Single(await DeliverAsync(m => m.Subject += " blue")).Folder);
        Assert.Equal("INBOX", Assert.Single(await DeliverAsync(m => m.Subject += " dark blue")).Folder);
        Assert.Equal("INBOX", Assert.Single(await DeliverAsync(m => m.Subject += " green")).Folder);
    }

    [Fact]
    public async Task Actions_do_what_they_say()
    {
        await using var mailbox = await _server.OpenMailboxAsync();
        await mailbox.CreateFolderAsync(Accounts.UmlautPath);
        try
        {
            await SaveAsync(
                Accounts.Rule("read", new SubjectCondition(["read"]), new MarkAsReadAction()) with { StopProcessing = false },
                Accounts.Rule("flag", new SubjectCondition(["flag"]), new FlagAction()) with { StopProcessing = false },
                Accounts.Rule("copy", new SubjectCondition(["copy"]), new CopyToFolderAction(Accounts.Umlauts)),
                Accounts.Rule("umlaut", new SubjectCondition(["umlaut"]), new MoveToFolderAction(Accounts.Umlauts)),
                Accounts.Rule("delete", new SubjectCondition(["delete"]), new DeleteAction()),
                Accounts.Rule("junk", new SubjectCondition(["junk"]), new MarkAsJunkAction()),
                Accounts.Rule("missing", new SubjectCondition(["missing"]), new MoveToFolderAction(Accounts.Missing)),
                Accounts.Rule("last", new SubjectCondition(["stop"]), new DeleteAction()));
            Assert.Equal(["INBOX Seen"], await PlacesAsync("read"));
            Assert.Equal(["Trash Seen, Flagged"], await PlacesAsync("read flag delete"));
            Assert.Equal([Accounts.UmlautPath + " None", "INBOX None"], (await PlacesAsync("copy", 2)).Order(StringComparer.Ordinal));
            Assert.Equal([Accounts.UmlautPath + " None"], await PlacesAsync("umlaut stop"));
            Assert.Equal(["Junk None"], await PlacesAsync("junk"));

            // The mail server keeps what it cannot file.
            Assert.Equal(["INBOX None"], await PlacesAsync("missing"));
        }
        finally
        {
            await mailbox.DeleteFolderAsync(Accounts.UmlautPath);
            await mailbox.DeleteFolderAsync(Accounts.UmlautPath.Split('/')[0]);
        }
    }

    [Fact]
    public async Task Mail_marked_as_spam_reaches_no_rule()
    {
        await SaveAsync(Accounts.Rule("all", new AllMessagesCondition(), new DeleteAction()));
        Assert.Equal("INBOX", Assert.Single(await DeliverAsync(m => m.Headers.Add("X-Spam-Flag", "YES"))).Folder);
        Assert.Equal("Trash", Assert.Single(await DeliverAsync(_ => { })).Folder);
    }

    private async Task<IEnumerable<string>> PlacesAsync(string words, int count = 1) =>
        (await DeliverAsync(message => message.Subject += " " + words, count)).Select(delivered => $"{delivered.Folder} {delivered.Flags}");

    private async Task SaveAsync(params IReadOnlyList<MailRule> rules)
    {
        var context = Accounts.ContextOf(_server);
        var provider = _server.CreateProvider();
        var current = await provider.ReadAsync(context, Token);
        var saved = await provider.ReplaceRulesAsync(new RuleSet(rules, IncludePrevious: false), current.Revision, context, Token);
        Assert.Equal(FilterState.Managed, saved.State);
    }

    private async Task<IReadOnlyList<Delivered>> DeliverAsync(Action<MimeMessage> change, int count = 1)
    {
        var subject = _server.NewSubject();
        await _server.SendAsync(LightServer.Colleague, subject, change);
        await using var mailbox = await _server.OpenMailboxAsync();
        return await mailbox.WaitAsync(subject, count);
    }

    private static MailboxAddress Address(string address) => new(null, address);

    private static void From(MimeMessage message, string address)
    {
        message.From.Clear();
        message.From.Add(new MailboxAddress("news@example.org is only my name", address));
    }

    private static void To(MimeMessage message, string address)
    {
        message.To.Clear();
        message.To.Add(Address(address));
    }

    private static void MoveToCc(MimeMessage message)
    {
        message.Cc.AddRange(message.To);
        To(message, "list@example.org");
    }

    private static void Text(MimeMessage message, string text) => message.Body = new TextPart("plain") { Text = text };

    private static void Attach(MimeMessage message, string disposition) => message.Body = new Multipart("mixed")
    {
        new TextPart("plain") { Text = "Hello" },
        new MimePart("image", "png") { Content = new MimeContent(new MemoryStream([1, 2, 3])), ContentDisposition = new ContentDisposition(disposition) }
    };
}
