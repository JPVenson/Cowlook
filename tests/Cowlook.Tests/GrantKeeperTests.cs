using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Providers.Mailcow.Api;
using Cowlook.Providers.Mailcow.Broker;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Every row of the state table of a grant (plan/00-r1-core, section 8.2).</summary>
public sealed class GrantKeeperTests : IDisposable
{
    private const string Alice = "alice@example.test";
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"grants-{Guid.NewGuid():N}")).FullName;
    private readonly FakeMailcowApi _api = new();
    private readonly TestClock _clock = new();
    private GrantList _grants;
    private GrantKeeper _keeper;

    public GrantKeeperTests()
    {
        _api.AddMailbox(Alice);
        (_grants, _keeper) = Start();
    }

    public void Dispose()
    {
        _keeper.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task The_first_sign_in_creates_one_entry_and_later_ones_use_it_again()
    {
        var first = await SignInAsync(Nothing);
        var entry = Assert.Single(_api.EntriesOf(Alice));
        Assert.Matches("^cowlook webmail mail\\.example [a-z0-9]{12}$", entry.Name);
        Assert.Equal(_api.Passwords[entry.Id], first.Password);
        Assert.Equal("2025-01-01 10:00:00", first.MailboxCreatedAt);
        Assert.True(first.Password!.Length >= 43);
        Assert.All(new Func<char, bool>[] { char.IsUpper, char.IsLower, char.IsDigit, sign => !char.IsLetterOrDigit(sign) },
            kind => Assert.Contains(first.Password, letter => kind(letter)));
        Assert.DoesNotContain(first.Password, first.ToString());

        var second = await SignInAsync(Held(first));
        Assert.Equal((first.GrantId, null), (second.GrantId, second.Password));
        Assert.Single(_api.EntriesOf(Alice));
    }

    [Fact]
    public async Task Two_browsers_at_the_same_time_get_the_same_app_password()
    {
        var both = await Task.WhenAll(SignInAsync(Nothing), SignInAsync(Nothing));
        Assert.Equal(both[0], both[1]);
        Assert.Single(_api.EntriesOf(Alice));
    }

    [Fact]
    public async Task A_grant_the_server_lost_is_replaced()
    {
        var lost = await SignInAsync(Nothing);
        _clock.Advance(TimeSpan.FromMinutes(5));
        var next = await SignInAsync(Nothing);
        Assert.NotEqual(lost.GrantId, next.GrantId);
        await _keeper.WorkAsync(_token);
        Assert.Equal(_api.Passwords[Assert.Single(_api.EntriesOf(Alice)).Id], next.Password);
        Assert.Null(_grants.Find(lost.GrantId));
    }

    [Theory]
    [InlineData("add", false), InlineData("add", true), InlineData("list", false), InlineData("policy", false)]
    public async Task A_failed_creation_refuses_the_sign_in_and_leaves_nothing_behind(string call, bool isAnswerLost)
    {
        void Fail(string made)
        {
            if (made == call)
            {
                throw new MailcowUnavailableException("lost");
            }
        }

        if (isAnswerLost)
        {
            _api.After = Fail;
        }
        else
        {
            _api.Before = Fail;
        }

        await Assert.ThrowsAsync<MailcowUnavailableException>(() => SignInAsync(Nothing));
        (_api.Before, _api.After) = (_ => { }, _ => { });
        await _keeper.WorkAsync(_token);
        Assert.Empty(_api.EntriesOf(Alice));
        Assert.Empty(_grants.All);
        Assert.NotNull((await SignInAsync(Nothing)).Password);
    }

    [Fact]
    public async Task A_crash_during_the_creation_is_cleaned_up_at_the_next_start()
    {
        // The process dies after mailcow has added the entry: nothing of the clean-up runs, only the file is left.
        var file = Path.Combine(_directory, "grants.json");
        byte[]? atCrash = null;
        _api.After = call => atCrash = call == "add" ? File.ReadAllBytes(file) : atCrash;
        await SignInAsync(Nothing);
        File.WriteAllBytes(file, atCrash!);

        Restart();
        Assert.Equal(GrantState.Removing, Assert.Single(_grants.All).State);
        await _keeper.WorkAsync(_token);
        Assert.Empty(_api.EntriesOf(Alice));
        Assert.Empty(_grants.All);
    }

    [Fact]
    public async Task A_removal_is_repeated_until_mailcow_confirms_it()
    {
        var grant = await SignInAsync(Nothing);
        _keeper.Release(grant.GrantId);
        _api.Before = _ => throw new MailcowUnavailableException("down");
        var attempts = new List<int>();
        for (var minute = 0; minute <= 200; minute++)
        {
            var before = _api.Calls.Count;
            await _keeper.WorkAsync(_token);
            if (_api.Calls.Count != before)
            {
                attempts.Add(minute);
            }

            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Equal([0, 1, 6, 21, 81, 141], attempts);
        _api.Before = _ => { };
        Restart();
        await _keeper.WorkAsync(_token);
        Assert.Empty(_api.EntriesOf(Alice));
        Assert.Empty(_grants.All);
    }

    [Theory]
    [InlineData(GrantEndReasons.PasswordChanged), InlineData(GrantEndReasons.MailboxUnavailable), InlineData(GrantEndReasons.CredentialRemoved)]
    [InlineData(GrantEndReasons.CredentialDisabled), InlineData(GrantEndReasons.Expired)]
    public async Task What_mailcow_takes_away_is_reported_until_the_server_has_let_go(string reason)
    {
        var grant = await SignInAsync(Nothing);
        var mailbox = _api.Mailboxes[Alice];
        switch (reason)
        {
            case GrantEndReasons.PasswordChanged:
                _api.Mailboxes[Alice] = mailbox with { PasswordStamp = "2026-12-27 12:30:00" };
                break;
            case GrantEndReasons.MailboxUnavailable:
                _api.InactiveDomains.Add("example.test");
                break;
            case GrantEndReasons.CredentialRemoved:
                _api.EntriesOf(Alice).Clear();
                break;
            case GrantEndReasons.CredentialDisabled:
                _api.EntriesOf(Alice)[0] = _api.EntriesOf(Alice)[0] with { IsActive = false };
                break;
            case GrantEndReasons.Expired:
                _clock.Advance(GrantKeeper.Lifetime - TimeSpan.FromHours(1));
                break;
        }

        Assert.Empty(_keeper.Sync(Held(grant)));
        _clock.Advance(TimeSpan.FromHours(1));
        await _keeper.WorkAsync(_token);
        Assert.Equal([new EndedGrant(grant.GrantId, reason)], _keeper.Sync(Held(grant)));
        Restart();
        Assert.Equal([new EndedGrant(grant.GrantId, reason)], _keeper.Sync(Held(grant)));
        Assert.Equal(new(false, reason), await _keeper.CheckAsync(grant.GrantId, _token));

        await _keeper.WorkAsync(_token);
        _keeper.Sync(Nothing);
        if (reason == GrantEndReasons.CredentialDisabled)
        {
            // The switch of the owner stays where it is, however long it takes.
            Assert.False(Assert.Single(_api.EntriesOf(Alice)).IsActive);
            Assert.Equal(GrantState.Suspended, Assert.Single(_grants.All).State);
        }
        else
        {
            Assert.Empty(_api.EntriesOf(Alice));
            Assert.Empty(_grants.All);
        }
    }

    [Fact]
    public async Task A_switched_off_entry_keeps_cowlook_out_until_its_owner_switches_it_on_or_deletes_it()
    {
        await SignInAsync(Nothing);
        var entry = _api.EntriesOf(Alice)[0];
        _api.EntriesOf(Alice)[0] = entry with { IsActive = false };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.Equal(SignInReasons.AccessDisabled, (await Assert.ThrowsAsync<SignInRefusedException>(() => SignInAsync(Nothing))).Reason);
            Assert.False(Assert.Single(_api.EntriesOf(Alice)).IsActive);
        }

        _api.EntriesOf(Alice)[0] = entry;
        var next = await SignInAsync(Nothing);
        await _keeper.WorkAsync(_token);
        Assert.Equal(_api.Passwords[Assert.Single(_api.EntriesOf(Alice)).Id], next.Password);

        _api.EntriesOf(Alice)[0] = _api.EntriesOf(Alice)[0] with { IsActive = false };
        await Assert.ThrowsAsync<SignInRefusedException>(() => SignInAsync(Held(next)));
        _api.EntriesOf(Alice).Clear();
        Assert.NotNull((await SignInAsync(Nothing)).Password);
    }

    [Fact]
    public async Task A_grant_missing_for_ten_minutes_is_removed_but_silence_of_the_server_is_not_missing()
    {
        var grant = await SignInAsync(Nothing);
        _clock.Advance(TimeSpan.FromHours(3));
        await _keeper.WorkAsync(_token);
        Assert.Equal(GrantState.Current, _grants.Find(grant.GrantId)!.State);

        _keeper.Sync(Nothing);
        _clock.Advance(TimeSpan.FromMinutes(9));
        _keeper.Sync(Nothing);
        Assert.Equal(GrantState.Current, _grants.Find(grant.GrantId)!.State);
        _keeper.Sync(Held(grant));
        _clock.Advance(TimeSpan.FromMinutes(9));
        _keeper.Sync(Nothing);
        _clock.Advance(TimeSpan.FromMinutes(10));
        _keeper.Sync(Nothing);
        await _keeper.WorkAsync(_token);
        Assert.Empty(_api.EntriesOf(Alice));
    }

    [Fact]
    public async Task A_lost_list_ends_what_the_server_holds_and_only_own_leftovers_are_deleted()
    {
        var lost = await SignInAsync(Nothing);
        var foreign = new[] { "My phone", "cowlook webmail other.example abcdefghijkl", "cowlook webmail mail.example notes", "cowlook webmail mail.example" };
        _api.EntriesOf(Alice).AddRange(foreign.Select((name, index) => new AppPasswordEntry(index + 1, name, IsActive: true)));
        _api.EntriesOf(Alice).Add(new(50, "cowlook webmail mail.example switchedoff1", IsActive: false));

        File.Delete(Path.Combine(_directory, "grants.json"));
        Restart();
        Assert.Equal([new EndedGrant(lost.GrantId, GrantEndReasons.Unknown)], _keeper.Sync(Held(lost)));
        var next = await SignInAsync(Nothing);
        Assert.Equal([1, 2, 3, 4, 50], _api.EntriesOf(Alice).Select(entry => entry.Id).Where(id => id <= 50).Order());
        Assert.Equal(next.Password, _api.Passwords[Assert.Single(_api.EntriesOf(Alice), entry => entry.Id > 50).Id]);
    }

    [Fact]
    public async Task While_mailcow_is_silent_running_access_continues_and_the_check_is_repeated()
    {
        var grant = await SignInAsync(Nothing);
        _api.Before = _ => throw new MailcowUnavailableException("down");
        _clock.Advance(TimeSpan.FromHours(1));
        await _keeper.WorkAsync(_token);
        Assert.Equal("unreachable", _keeper.MailcowState);
        Assert.Equal(new(null, null), await _keeper.CheckAsync(grant.GrantId, _token));
        Assert.Empty(_keeper.Sync(Held(grant)));

        var calls = _api.Calls.Count;
        await _keeper.WorkAsync(_token);
        Assert.Equal(calls, _api.Calls.Count);
        _api.Before = _ => { };
        _clock.Advance(TimeSpan.FromMinutes(5));
        await _keeper.WorkAsync(_token);
        Assert.Equal("ok", _keeper.MailcowState);
        Assert.Equal(new(true, null), await _keeper.CheckAsync(grant.GrantId, _token));
    }

    [Fact]
    public async Task The_gate_refuses_with_the_reason_and_creates_nothing()
    {
        var usual = _api.Mailboxes[Alice];
        await RefuseAsync(SignInReasons.PasswordChangeRequired, usual with { MustChangePassword = true });
        await RefuseAsync(SignInReasons.MailboxInactive, usual with { IsActive = false });
        await RefuseAsync(SignInReasons.MailboxInactive, usual with { IsShared = true });
        await RefuseAsync(SignInReasons.MailboxInactive, null);
        _api.InactiveDomains.Add("example.test");
        await RefuseAsync(SignInReasons.MailboxInactive, usual);
        Assert.Equal(SignInReasons.NoMailbox, (await Assert.ThrowsAsync<SignInRefusedException>(
            () => _keeper.SignInAsync(null, null, Nothing, _token))).Reason);
        Assert.Empty(_api.EntriesOf(Alice));
        Assert.Empty(_grants.All);

        async Task RefuseAsync(string reason, MailcowMailbox? mailbox)
        {
            _api.Mailboxes.Remove(Alice);
            if (mailbox is not null)
            {
                _api.Mailboxes[Alice] = mailbox;
            }

            Assert.Equal(reason, (await Assert.ThrowsAsync<SignInRefusedException>(() => SignInAsync(Nothing))).Reason);
        }
    }

    [Theory]
    [InlineData("alice@example.test", true), InlineData("example.test", true), InlineData("*.test", true)]
    [InlineData("bob@example.test", false), InlineData("test", false), InlineData("ample.test", false), InlineData("*.example.test", false)]
    public async Task Only_mailboxes_the_operator_allows_get_in(string allowed, bool isAllowed)
    {
        var gate = new SignInGate(_api, Options([allowed]));
        if (isAllowed)
        {
            Assert.Equal(Alice, (await gate.RequireAsync(Alice, _token)).Address);
            return;
        }

        Assert.Equal(SignInReasons.NotAllowed, (await Assert.ThrowsAsync<SignInRefusedException>(() => gate.RequireAsync(Alice, _token))).Reason);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task The_listed_senders_name_nobody_else()
    {
        const string Bob = "bob@example.test";
        _api.Mailboxes[Alice] = _api.Mailboxes[Alice] with { SenderPermissions = [Bob, "@third.test", "*"] };
        _api.AliasDomains["alias.test"] = "example.test";
        _api.AliasDomains["foreign-alias.test"] = "foreign.test";
        _api.Aliases["example.test"] =
        [
            new("office@example.test", [Alice], MaySend: true), new("team@example.test", [Alice, Bob], MaySend: true),
            new("receive-only@example.test", [Alice], MaySend: false), new("bobs@example.test", [Bob], MaySend: true),
            new("@example.test", [Alice], MaySend: true)
        ];
        var details = (await new SenderDirectory(_api, _clock).FindAsync(Alice, _token))!;
        Assert.Equal(["example.test", "alias.test"], details.Domains);
        Assert.Equal(
            [
                new(Alice, "ownAddress"), new("alice@alias.test", "aliasDomain"), new("office@example.test", "alias"),
                new("team@example.test", "sharedAlias"), new("*@example.test", "catchAll"), new(Bob, "acl"), new("bob@alias.test", "acl"),
                new("*@third.test", "acl"), new("*", "acl")
            ], details.Senders);
    }

    [Fact]
    public async Task The_sweep_takes_what_nobody_needs_and_only_everywhere_what_is_in_use()
    {
        _api.AddMailbox("bob@example.test");
        _api.AddMailbox("carol@example.test");
        var alice = await SignInAsync(Nothing);
        var used = Assert.Single(_api.EntriesOf(Alice)).Id;
        foreach (var mailbox in _api.Mailboxes.Keys)
        {
            var first = _api.EntriesOf(mailbox).Count * 10 + mailbox.Length;
            _api.EntriesOf(mailbox).AddRange([new(first, "My phone", IsActive: true), new(first + 100, "cowlook webmail mail.example abcdefghijkl", IsActive: true),
                new(first + 200, "cowlook webmail mail.example switchedoff1", IsActive: false), new(first + 300, "cowlook webmail other.example abcdefghijkl", IsActive: true)]);
        }

        // Only the mailbox the broker knows, and there not what somebody works with.
        Assert.Equal(new SweepResult(Mailboxes: 1, Removed: 1, SwitchedOff: 1), await SweepAsync(isEverywhere: false));
        Assert.Contains(_api.EntriesOf(Alice), entry => entry.Id == used);
        Assert.Equal([], _keeper.Sync(Held(alice)));
        Assert.DoesNotContain("mailboxes", _api.Calls);

        Assert.Equal(new SweepResult(Mailboxes: 3, Removed: 3, SwitchedOff: 3), await SweepAsync(isEverywhere: true));
        Assert.All(_api.Mailboxes.Keys, mailbox => Assert.Equal(["My phone", "cowlook webmail mail.example switchedoff1", "cowlook webmail other.example abcdefghijkl"],
            _api.EntriesOf(mailbox).Select(entry => entry.Name)));

        // The server learns it, and the next sign-in is not given the password that no longer works.
        Assert.Equal([new EndedGrant(alice.GrantId, GrantEndReasons.CredentialRemoved)], _keeper.Sync(Held(alice)));
        Assert.Equal([], _keeper.Sync(Nothing));
        Assert.Empty(_grants.All);
        Assert.NotNull((await SignInAsync(Nothing)).Password);
        Assert.Equal(new SweepResult(Mailboxes: 3, Removed: 1, SwitchedOff: 3), await SweepAsync(isEverywhere: true));
    }

    [Fact]
    public async Task The_sweep_goes_past_one_mailbox_with_a_problem_but_not_on_without_mailcow()
    {
        for (var number = 0; number < 6; number++)
        {
            _api.AddMailbox($"person{number}@example.test");
            _api.EntriesOf($"person{number}@example.test").Add(new(number + 1, "cowlook webmail mail.example abcdefghijkl", IsActive: true));
        }

        var lists = 0;
        _api.Before = call => _ = call == "list" && ++lists == 2 ? throw new MailcowUnavailableException("one") : 0;
        Assert.Equal(new SweepResult(Mailboxes: 7, Removed: 5, Failed: 1), await SweepAsync(isEverywhere: true));
        _api.Before = call => _ = call == "list" ? throw new MailcowUnavailableException("all") : 0;
        Assert.Equal(new SweepResult(Mailboxes: 3, Failed: 3, Problem: "all"), await SweepAsync(isEverywhere: true));
        _api.Before = _ => throw new MailcowRefusedException("the key");
        Assert.Equal(new SweepResult(Problem: "the key"), await SweepAsync(isEverywhere: true));
        _api.Before = _ => { };
        Assert.Equal(new SweepResult(Mailboxes: 7, Removed: 1), await SweepAsync(isEverywhere: true));
    }

    private Task<SweepResult> SweepAsync(bool isEverywhere) => new GrantSweeper(_api, _keeper, _grants, NullLogger<GrantSweeper>.Instance).SweepAsync(isEverywhere, _token);

    private static HashSet<string> Held(params BrokerSignIn[] signIns) => [.. signIns.Select(signIn => signIn.GrantId)];

    private Task<BrokerSignIn> SignInAsync(IReadOnlySet<string> held) => _keeper.SignInAsync(Alice, "Alice", held, _token);

    private void Restart()
    {
        _keeper.Dispose();
        (_grants, _keeper) = Start();
    }

    private (GrantList Grants, GrantKeeper Keeper) Start()
    {
        var options = Options(null);
        var grants = new GrantList(_directory);
        var keeper = new GrantKeeper(_api, new SignInGate(_api, options), grants, options.Mailcow, _clock, NullLogger<GrantKeeper>.Instance);
        keeper.RecoverAfterStart();
        return (grants, keeper);
    }

    private static BackEndOptions Options(string[]? allowed) => new("mailcow", "mailcow", "mailcow", "mail.example",
        new("https://mail.example/"), allowed, TrustAnchorFile: null, new("client", new("s", "s"), new("k", "k"), "mail.example"),
        new(new("mail.example", 993), 400), new("mail.example", 465), new(true, false, false), new(new("mail.example", 4190)));
}
