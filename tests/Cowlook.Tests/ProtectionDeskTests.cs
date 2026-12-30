using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Broker;
using Xunit;

namespace Cowlook.Tests;

public sealed class ProtectionDeskTests
{
    private const string Alice = "alice@example.test";
    private readonly FakeMailcowApi _api = new();
    private readonly ProtectionDesk _desk;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public ProtectionDeskTests()
    {
        _desk = new(_api);
        _api.AddMailbox(Alice);
    }

    [Fact]
    public async Task What_mailcow_has_is_told_in_words_and_a_mailbox_that_is_gone_has_nothing()
    {
        _api.Senders.AddRange([new(1, "example.test", "*@partner.example", true), new(2, Alice, "spam@evil.example", false), new(3, "ben@example.test", "secret@friend.example", true)]);
        _api.Transport = new("daily", "add_header", EncryptedArrival: true, EncryptedSending: false);
        var found = (await _desk.ReadAsync(Alice, _token))!;
        Assert.Equal((JunkStrictness.Usual, 8, 15, "daily", "junk", true, false), (found.Strictness, found.JunkScore, found.RefuseScore, found.HeldBackMail, found.HeldBackKinds, found.EncryptedArrival, found.EncryptedSending));
        Assert.Equal([new("*@partner.example", true, IsForDomain: true), new("spam@evil.example", false)], found.Senders);
        Assert.Null(await _desk.ReadAsync("nobody@example.test", _token));
    }

    [Theory]
    [InlineData(8, 15, JunkStrictness.Strict, 4.8)]
    [InlineData(8, 15, JunkStrictness.Lenient, 12.8)]
    [InlineData(5, 7, JunkStrictness.Lenient, 6.5)]
    [InlineData(6, 6, JunkStrictness.Lenient, 6)]
    public async Task The_filter_becomes_stricter_or_more_lenient_and_refuses_as_before(double junk, double refuse, string strictness, double expected)
    {
        _api.UsualScore = (junk, refuse);
        Assert.True(await _desk.ChangeAsync(Alice, new(Strictness: strictness), _token));
        Assert.Equal((expected, refuse), _api.Scores[Alice]);
        Assert.True(await _desk.ChangeAsync(Alice, new(Strictness: JunkStrictness.Usual), _token));
        Assert.Empty(_api.Scores);
    }

    [Fact]
    public async Task Numbers_from_elsewhere_are_somebodys_own_and_stay_with_every_other_change()
    {
        _api.Scores[Alice] = (3, 20);
        Assert.True(await _desk.ChangeAsync(Alice, new(HeldBackMail: "weekly", HeldBackKinds: "all", EncryptedSending: true), _token));
        var found = (await _desk.ReadAsync(Alice, _token))!;
        Assert.Equal((JunkStrictness.Own, 3, 20, "weekly", "all", false, true), (found.Strictness, found.JunkScore, found.RefuseScore, found.HeldBackMail, found.HeldBackKinds, found.EncryptedArrival, found.EncryptedSending));
        Assert.Equal("all", _api.Transport.QuarantineKinds);
    }

    [Theory]
    [InlineData("Ann@Example.org", "ann@example.org")]
    [InlineData(" example.org ", "*@example.org")]
    [InlineData("@example.org", "*@example.org")]
    [InlineData("*@example.org", "*@example.org")]
    [InlineData("bücher.example", "*@xn--bcher-kva.example")]
    [InlineData("ann+shop@example.org", null)]
    [InlineData("ann@example", null)]
    [InlineData("*", null)]
    [InlineData("*@*.example.org", null)]
    [InlineData("two words.example", null)]
    [InlineData("a@b.example, c@d.example", null)]
    public async Task A_sender_is_written_as_mailcow_wants_it_or_refused(string typed, string? expected)
    {
        Assert.Equal(expected is not null, await _desk.ChangeAsync(Alice, new(Sender: new(typed, true)), _token));
        Assert.Equal(expected, _api.Senders.SingleOrDefault()?.Pattern);
    }

    [Fact]
    public async Task A_sender_is_in_one_list_only_and_entries_of_others_stay()
    {
        _api.Senders.AddRange([new(1, "example.test", "*@partner.example", true), new(2, "ben@example.test", "ann@example.org", true)]);
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("ann@example.org", true)), _token));
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("ann@example.org", true)), _token));
        Assert.True(Assert.Single(Own).IsTrusted);
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("ann@example.org", false)), _token));
        Assert.False(Assert.Single(Own).IsTrusted);

        // Somebody who has mail of a partner refused does not take the entry of the administrator away.
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("partner.example", null)), _token));
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("ann@example.org", null)), _token));
        Assert.Equal([1, 2], _api.Senders.Select(sender => sender.Id));
    }

    [Fact]
    public async Task A_full_list_takes_nobody_else_but_still_changes()
    {
        _api.Senders.AddRange(Enumerable.Range(1, 500).Select(number => new Providers.Mailcow.Api.MailcowListedSender(number, Alice, $"{number}@example.org", true)));
        Assert.False(await _desk.ChangeAsync(Alice, new(Sender: new("one@more.example", true)), _token));
        Assert.True(await _desk.ChangeAsync(Alice, new(Sender: new("7@example.org", false)), _token));
        Assert.Equal((500, 1), (Own.Count(), Own.Count(sender => !sender.IsTrusted)));
    }

    private IEnumerable<Providers.Mailcow.Api.MailcowListedSender> Own => _api.Senders.Where(sender => sender.Owner == Alice);
}
