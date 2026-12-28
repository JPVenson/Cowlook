using System.Text;
using Cowlook.Core.Rules;
using MailKit;
using MimeKit;
using Xunit;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>cowlook's script between the filters mailcow runs before and after it (spike G7), and what leaves the mailbox.</summary>
public sealed class MailcowTests(MailcowServer server) : ServerTests(server), IClassFixture<MailcowServer>
{
    // Long enough for a reply to arrive that should not have been sent.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(6);

    private readonly MailcowServer _server = server;
    private readonly string _marker = Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Without_the_authority_of_the_server_nothing_is_sent()
    {
        var asked = false;
        var account = _server.Account with
        {
            TrustAnchorFile = null,
            GetCredentialAsync = _ =>
            {
                asked = true;
                return ValueTask.FromResult(new FilterCredential("x", "x"));
            }
        };
        var provider = new SieveFilterProviderFactory(TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<SieveFilterProvider>.Instance)
            .Create(account).Rules;
        var exception = await Assert.ThrowsAsync<FilterException>(() => provider.ReadAsync(Accounts.ContextOf(_server), Token));
        Assert.Equal(FilterError.BackendUnavailable, exception.Error);
        Assert.Contains("certificate", exception.Message, StringComparison.Ordinal);
        Assert.False(asked);
    }

    [Fact]
    public async Task Rules_and_the_former_script_both_apply_and_spam_still_reaches_junk()
    {
        var old = $$"""
            require ["fileinto", "imap4flags", "variables"];
            set "cl_me_to" "";
            if header :contains "subject" "oldfile" { fileinto "Archive"; stop; }
            if header :contains "subject" "oldflag" { addflag "\\Flagged"; }
            """.ReplaceLineEndings("\r\n");
        var provider = _server.CreateProvider();
        var taken = await TakeOverAsync(provider, old, includePrevious: true);
        var saved = await provider.ReplaceRulesAsync(new RuleSet(
        [
            Accounts.Rule("read", new SubjectCondition(["newread"]), new MarkAsReadAction()) with { StopProcessing = false },
            Accounts.Rule("file", new SubjectCondition(["newfile"]), new DeleteAction()),
            Accounts.Rule("me", new RecipientIsMeCondition(RecipientScope.Only), new FlagAction()) with
            {
                Exceptions = [new HeaderCondition("Subject", ["oldfile", "plain"])]
            }
        ], IncludePrevious: true), taken.Revision, Accounts.ContextOf(_server), Token);

        Assert.Equal("INBOX None", await PlaceAsync("plain"));
        Assert.Equal("Archive None", await PlaceAsync("oldfile"));

        // A flag set before the former script survives it. A stopped message does not get there.
        Assert.Equal("Archive Seen", await PlaceAsync("newread oldfile"));
        Assert.Equal("Trash None", await PlaceAsync("newfile oldfile"));
        Assert.Equal("INBOX Flagged", await PlaceAsync("nothing special"));
        Assert.Equal("Junk None", await PlaceAsync("newread newfile oldfile", message => message.Headers.Add("X-Spam-Flag", "YES")));

        // Without the switch the former script is as good as gone, but its bytes are untouched.
        var off = await provider.ReplaceRulesAsync(saved.Rules with { IncludePrevious = false }, saved.Revision, Accounts.ContextOf(_server), Token);
        Assert.Equal("INBOX None", await PlaceAsync("plain oldfile"));
        Assert.Equal(old, off.PreviousScript!.Script!.ToText());

        // A script that disappears is skipped.
        await provider.ReplaceRulesAsync(saved.Rules, off.Revision, Accounts.ContextOf(_server), Token);
        await using (var client = await _server.LogInAsync())
        {
            await client.DeleteScriptAsync("old", Token);
            await client.LogoutAsync();
        }

        Assert.Equal("INBOX None", await PlaceAsync("plain oldfile"));
        Assert.Equal("Trash None", await PlaceAsync("newfile"));
    }

    [Fact]
    public async Task An_automatic_reply_answers_each_sender_once_with_the_right_text()
    {
        var provider = _server.CreateProvider();
        var context = Accounts.ContextOf(_server);
        var reply = new AutomaticReply
        {
            Mode = AutomaticReplyMode.Scheduled,
            Start = DateTimeOffset.UtcNow.AddHours(-1),
            End = DateTimeOffset.UtcNow.AddHours(1),
            Subject = $"{_marker} Größe ${{x}}",
            Text = "Drinnen ä ${y} \"q\"\n.\n..x\nEnde",
            ExternalText = "Draußen"
        };
        var saved = await provider.ApplyAsync(new(reply), FilterSnapshot.NoScript, context, Token);
        await using var colleague = await OpenAsync(MailcowServer.Colleague);
        await using var outsider = await OpenAsync(MailcowServer.OutsiderMailbox);

        Assert.Equal("INBOX None", await PlaceAsync("first"));
        var answer = Assert.Single(await colleague.WaitAsync(_marker)).Message;
        Assert.Equal(reply.Subject, answer.Subject);
        Assert.Equal(("Müller, Jörg", _server.User), (answer.From.Mailboxes.Single().Name, answer.From.Mailboxes.Single().Address));
        Assert.Equal(reply.Text, TextOf(answer));

        // The same sender again, a mailing list and spam: no further reply.
        await PlaceAsync("second");
        await PlaceAsync("list", message => message.Headers.Add("List-Id", "<list.example.org>"));
        await PlaceAsync("spam", message => message.Headers.Add("X-Spam-Flag", "YES"));

        // The envelope decides who gets the internal text. A forged From line does not help.
        await PlaceAsync("outside", message => Forge(message, _server.User), login: MailcowServer.OutsiderMailbox, envelopeSender: MailcowServer.Outsider);
        Assert.Equal("Draußen", TextOf(Assert.Single(await outsider.WaitAsync(_marker)).Message));
        await Task.Delay(Settle, Token);
        Assert.Single(await colleague.FindAsync(_marker));

        // Another text goes out at once. A period in the future sends nothing.
        saved = await provider.ApplyAsync(new(reply with { Text = "Neu" }), saved.Revision, context, Token);
        await PlaceAsync("third");
        Assert.Equal(["Neu"], (await colleague.WaitAsync(_marker, 2)).Skip(1).Select(entry => TextOf(entry.Message)));
        await provider.ApplyAsync(new(reply with { Text = "Später", Start = DateTimeOffset.UtcNow.AddMinutes(50) }), saved.Revision, context, Token);
        await PlaceAsync("fourth");
        await Task.Delay(Settle, Token);
        Assert.Equal(2, (await colleague.FindAsync(_marker)).Count);
    }

    [Fact]
    public async Task A_former_script_goes_on_answering_and_two_replies_never_run_together()
    {
        var old = OldReply(_marker + " old");
        var provider = _server.CreateProvider();
        var context = Accounts.ContextOf(_server);
        var taken = await TakeOverAsync(provider, old, includePrevious: true);
        await using var colleague = await OpenAsync(MailcowServer.Colleague);
        await PlaceAsync("first");
        Assert.Single(await colleague.WaitAsync(_marker + " old"));

        var reply = new AutomaticReply { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "New", Subject = _marker + " new" };
        var refused = await Assert.ThrowsAsync<FilterException>(() => provider.ApplyAsync(new(reply), taken.Revision, context, Token));
        Assert.Equal(FilterError.TwoReplies, refused.Error);
        await provider.ApplyAsync(new(reply, IncludePrevious: false), taken.Revision, context, Token);
        await PlaceAsync("second");
        Assert.Single(await colleague.WaitAsync(_marker + " new"));
        await Task.Delay(Settle, Token);
        Assert.Equal(2, (await colleague.FindAsync(_marker)).Count);
    }

    [Fact]
    public async Task Two_replies_at_once_are_a_run_time_error_for_the_mail_server()
    {
        // The state cowlook warns about: a program added a reply to the former script while cowlook's was on.
        var provider = _server.CreateProvider();
        var context = Accounts.ContextOf(_server);
        var taken = await TakeOverAsync(provider, "keep;\r\n", includePrevious: true);
        var reply = new AutomaticReply { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "New", Subject = _marker + " new" };
        var saved = await provider.ApplyAsync(new(reply), taken.Revision, context, Token);
        await provider.ReplaceRulesAsync(
            new RuleSet([Accounts.Rule("flag", new AllMessagesCondition(), new FlagAction()) with { StopProcessing = false }], true), saved.Revision, context, Token);
        await using (var client = await _server.LogInAsync())
        {
            await client.PutScriptAsync("old", Encoding.UTF8.GetBytes(OldReply(_marker + " old")), Token);
            await client.LogoutAsync();
        }

        Assert.Equal([FilterWarnings.TwoReplies], (await provider.ReadAsync(context, Token)).Warnings);
        Assert.Equal("INBOX None", await PlaceAsync("both"));
        await Task.Delay(Settle, Token);
        await using var colleague = await OpenAsync(MailcowServer.Colleague);
        Assert.Empty(await colleague.FindAsync(_marker));
    }

    [Fact]
    public async Task Forwarding_sends_one_message_per_address_and_obeys_the_copy_switch()
    {
        var provider = _server.CreateProvider();
        var context = Accounts.ContextOf(_server);
        var old = $"require [\"copy\", \"fileinto\"];\r\nredirect :copy \"{MailcowServer.Colleague}\";\r\nfileinto \"Archive\";\r\n";
        var taken = await TakeOverAsync(provider, old, includePrevious: true);
        var kept = await provider.ApplyAsync(new(Forwarding: new MailForwarding(true, [MailcowServer.Colleague])), taken.Revision, context, Token);
        await using var colleague = await OpenAsync(MailcowServer.Colleague);
        await using var own = await _server.OpenMailboxAsync();

        // Both scripts redirect to the same address.
        var both = await SendAsync("both", login: MailcowServer.OutsiderMailbox);
        Assert.Equal("Archive", Assert.Single(await own.WaitAsync(both)).Folder);
        Assert.Single(await colleague.WaitAsync(both));
        await Task.Delay(Settle, Token);
        Assert.Single(await colleague.FindAsync(both));

        await provider.ApplyAsync(new(Forwarding: new MailForwarding(true, [MailcowServer.Colleague], KeepCopy: false)), kept.Revision, context, Token);
        var gone = await SendAsync("gone", login: MailcowServer.OutsiderMailbox);
        Assert.Single(await colleague.WaitAsync(gone));
        await Task.Delay(Settle, Token);
        Assert.Empty(await own.FindAsync(gone));

        var spam = await SendAsync("spam", message => message.Headers.Add("X-Spam-Flag", "YES"), MailcowServer.OutsiderMailbox);
        Assert.Equal("Junk", Assert.Single(await own.WaitAsync(spam)).Folder);
        Assert.Empty(await colleague.FindAsync(spam));
    }

    private string OldReply(string subject) =>
        $"require [\"vacation\"];\r\nvacation :days 1 :handle \"{Guid.NewGuid():N}\" :subject \"{subject}\" :addresses [\"{_server.User}\"] \"Old\";\r\n";

    private async Task<FilterSnapshot> TakeOverAsync(SieveFilterProvider provider, string old, bool includePrevious)
    {
        await using (var client = await _server.LogInAsync())
        {
            Assert.Equal(new(true, ""), await client.PutScriptAsync("old", Encoding.UTF8.GetBytes(old), Token));
            await client.SetActiveAsync("old", Token);
            await client.LogoutAsync();
        }

        var context = Accounts.ContextOf(_server);
        var foreign = await provider.ReadAsync(context, Token);
        return await provider.ActivateAsync(new ActivationRequest(foreign.ActiveScript!.Reference, includePrevious), context, Token);
    }

    private async Task<Mailbox> OpenAsync(string address)
    {
        // Replies carry the marker instead of the subject of a message.
        _server.Remember(_marker);
        return await _server.OpenMailboxAsync(address);
    }

    private async Task<string> SendAsync(string words, Action<MimeMessage>? change = null, string login = MailcowServer.Colleague, string? envelopeSender = null)
    {
        var subject = _server.NewSubject();
        await _server.SendAsync(login, subject, message =>
        {
            message.Subject += " " + words;
            change?.Invoke(message);
        }, envelopeSender: envelopeSender);
        return subject;
    }

    private async Task<string> PlaceAsync(
        string words, Action<MimeMessage>? change = null, string login = MailcowServer.Colleague, string? envelopeSender = null)
    {
        var subject = await SendAsync(words, change, login, envelopeSender);
        await using var mailbox = await _server.OpenMailboxAsync();
        var delivered = Assert.Single(await mailbox.WaitAsync(subject));
        return $"{delivered.Folder} {delivered.Flags}";
    }

    private static string TextOf(MimeMessage message) => (message.TextBody ?? "").ReplaceLineEndings("\n").TrimEnd('\n');

    private static void Forge(MimeMessage message, string from)
    {
        message.From.Clear();
        message.From.Add(new MailboxAddress("The boss", from));
    }
}
