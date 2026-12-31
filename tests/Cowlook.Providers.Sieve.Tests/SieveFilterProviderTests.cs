using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Cowlook.Providers.Sieve.Script;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Providers.Sieve.Tests;

public sealed class SieveFilterProviderTests : IAsyncDisposable
{
    private const string OldScript = "require [\"fileinto\"];\r\nif header :contains \"subject\" \"old\" { fileinto \"Archive\"; }\r\n";
    private const string OldReply = "require [\"vacation\"];\r\nVACATION \"I am away.\";\r\n";

    private static readonly RuleSet OneRule =
        new([Sample.Rule("One", new SubjectCondition(["x"]), new MoveToFolderAction(Sample.Newsletters)) with { Id = default }], IncludePrevious: true);

    private static readonly AutomaticReply Away = new() { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "Away" };

    private readonly FakeMailbox _mailbox = new();
    private readonly SieveFilterProvider _provider;

    public SieveFilterProviderTests() => _provider = new SieveFilterProvider(
        new FilterAccount(AccountId.New(), new("mail.example.org", 4190), _ => throw new InvalidOperationException()),
        _mailbox.ConnectAsync, ManageSieveLimits.Default, new SemaphoreSlim(4), TimeProvider.System, NullLogger.Instance);

    public ValueTask DisposeAsync() => _mailbox.DisposeAsync();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private RuleCapabilities Capabilities => ((IRuleProvider)_provider).Capabilities;

    [Fact]
    public async Task The_first_rule_creates_and_activates_the_script_without_a_question()
    {
        Assert.False(Capabilities.IsSupported);
        var empty = await ReadAsync();
        Assert.Equal((FilterState.Empty, FilterSnapshot.NoScript), (empty.State, empty.Revision));
        Assert.True(Capabilities.IsSupported);
        Assert.Empty(empty.Rules.Rules);

        var saved = await ReplaceAsync(OneRule, empty.Revision);
        Assert.Equal((FilterState.Managed, "cowlook"), (saved.State, _mailbox.Active));
        Assert.Equal("One", Assert.Single(saved.Rules.Rules).Name);
        Assert.Null(saved.PreviousScript);
        Assert.Null(saved.ReplacedScript);
        Assert.False(saved.Rules.IncludePrevious);
        Assert.Equal(
            ["CONNECT", "LISTSCRIPTS", "CHECKSCRIPT", "LISTSCRIPTS", "PUTSCRIPT", "SETACTIVE", "LISTSCRIPTS", "GETSCRIPT", "LOGOUT"], _mailbox.Commands);

        // The same content again writes nothing.
        var again = await ReplaceAsync(saved.Rules, saved.Revision);
        Assert.Equal((saved.Revision, saved.Versions), (again.Revision, again.Versions));
        Assert.DoesNotContain("PUTSCRIPT", _mailbox.Commands);

        // A change replaces the active script in place, and the replaced version comes back for the store.
        var changed = await ReplaceAsync(RuleSet.Empty, saved.Revision);
        Assert.Equal(saved.CowlookScript!.Content.ToArray(), changed.ReplacedScript!.Content.ToArray());
        Assert.True(changed.ReplacedScript.WrittenByCowlook);
        Assert.DoesNotContain("SETACTIVE", _mailbox.Commands);
        Assert.Equal((FilterState.Managed, "cowlook"), (changed.State, _mailbox.Active));
    }

    [Fact]
    public async Task Another_script_is_shown_and_left_alone_until_the_user_confirms()
    {
        Activate("sogo", OldScript + "# redirect\r\n");
        var foreign = await ReadAsync();
        Assert.Equal(FilterState.ForeignActive, foreign.State);
        Assert.Equal(("sogo", ScriptFindings.Redirect), (foreign.ActiveScript!.Name, foreign.ActiveScript.Findings));
        Assert.StartsWith(OldScript, foreign.ActiveScript.ToText(), StringComparison.Ordinal);

        Assert.Equal(FilterError.ForeignActiveScript, (await FailAsync(() => ReplaceAsync(OneRule, foreign.Revision))).Error);
        Assert.Equal(FilterError.ForeignActiveScript, (await FailAsync(() => ApplyAsync(new(Away), foreign.Revision))).Error);
        Assert.Equal(FilterError.ForeignActiveScript, (await FailAsync(() => _provider.RestoreAsync(new(RestoreKind.LastVersion, null), foreign.Revision, Sample.Context, Token))).Error);
        Assert.Equal(FilterError.ForeignActiveScript, (await FailAsync(() => _provider.ReleaseAsync(foreign.Revision, Sample.Context, Token))).Error);
        Assert.Equal(("sogo", null), (_mailbox.Active, _mailbox["cowlook"]));

        var taken = await TakeOverAsync(foreign, includePrevious: null);
        Assert.Equal((FilterState.Managed, "cowlook"), (taken.State, _mailbox.Active));
        Assert.Equal(("sogo", true, false), (taken.PreviousScript!.Name, taken.PreviousScript.IsIncluded, taken.PreviousScript.IsMissing));
        Assert.EndsWith("\r\ninclude :personal :optional \"sogo\";\r\n", _mailbox["cowlook"], StringComparison.Ordinal);
        Assert.Equal(OldScript + "# redirect\r\n", _mailbox["sogo"]);

        // The rules come before the old script, and the switch turns it off without touching it.
        var saved = await ReplaceAsync(OneRule, taken.Revision);
        Assert.True(_mailbox["cowlook"]!.IndexOf("# rule:[One]", StringComparison.Ordinal) < _mailbox["cowlook"]!.IndexOf("include :personal", StringComparison.Ordinal));
        var off = await ReplaceAsync(saved.Rules with { IncludePrevious = false }, saved.Revision);
        Assert.False(off.PreviousScript!.IsIncluded);
        Assert.DoesNotContain("include :personal", _mailbox["cowlook"], StringComparison.Ordinal);
        Assert.NotEqual(saved.Versions.Rules, off.Versions.Rules);
        Assert.Equal(OldScript + "# redirect\r\n", _mailbox["sogo"]);
    }

    [Fact]
    public async Task A_take_over_needs_the_script_the_user_has_seen()
    {
        Activate("sogo", OldScript);
        var foreign = await ReadAsync();
        _mailbox["sogo"] = OldReply;
        var conflict = await FailAsync(() => TakeOverAsync(foreign, includePrevious: true));
        Assert.Equal((FilterError.Conflict, FilterState.ForeignActive), (conflict.Error, conflict.Current!.State));
        Assert.Equal(OldReply, conflict.Current.ActiveScript!.ToText());
        Assert.Null(_mailbox["cowlook"]);
        Assert.Equal(FilterState.Managed, (await TakeOverAsync(conflict.Current, includePrevious: false)).State);
        Assert.DoesNotContain("include :personal", _mailbox["cowlook"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_change_by_another_program_is_a_conflict_with_the_fresh_state()
    {
        var saved = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var edited = _mailbox["cowlook"]!.Replace("fileinto", "# fileinto", StringComparison.Ordinal);
        _mailbox["cowlook"] = edited;
        var conflict = await FailAsync(() => ReplaceAsync(RuleSet.Empty, saved.Revision));
        Assert.Equal((FilterError.Conflict, FilterState.ModifiedExternally), (conflict.Error, conflict.Current!.State));
        Assert.Empty(conflict.Current.Rules.Rules);
        Assert.Equal(edited, _mailbox["cowlook"]);

        // Even with the right revision nothing but restoring is possible.
        Assert.Equal(FilterError.ModifiedExternally, (await FailAsync(() => ReplaceAsync(RuleSet.Empty, conflict.Current.Revision))).Error);
        Assert.Equal(FilterError.ModifiedExternally, (await FailAsync(() => _provider.ActivateAsync(new(conflict.Current.ActiveScript!.Reference), Sample.Context, Token))).Error);
        Assert.Equal(edited, _mailbox["cowlook"]);

        var restored = await _provider.RestoreAsync(new(RestoreKind.LastVersion, null), conflict.Current.Revision, Sample.Context, Token);
        Assert.Equal((FilterState.Managed, saved.Revision), (restored.State, restored.Revision));
        Assert.Equal((edited, false), (Encoding.UTF8.GetString(restored.ReplacedScript!.Content.Span), restored.ReplacedScript.WrittenByCowlook));
    }

    [Fact]
    public async Task A_change_during_the_save_is_noticed_as_well()
    {
        var saved = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        foreach (var interference in new Action[]
        {
            () => _mailbox["cowlook"] += "# x\r\n",
            () => Activate("sogo", OldScript),
            () => _mailbox.Active = null
        })
        {
            var before = _mailbox["cowlook"];
            _mailbox.Interfere = (command, _) =>
            {
                if (command == "CHECKSCRIPT")
                {
                    interference();
                    before = _mailbox["cowlook"];
                }
            };
            var conflict = await FailAsync(() => ReplaceAsync(RuleSet.Empty, saved.Revision));
            Assert.Equal(FilterError.Conflict, conflict.Error);
            Assert.NotEqual(FilterState.Managed, conflict.Current!.State);
            Assert.Equal(before, _mailbox["cowlook"]);
            Assert.DoesNotContain("PUTSCRIPT", _mailbox.Commands);
            _mailbox.Interfere = null;
            Activate("cowlook", saved.CowlookScript!.ToText());
        }
    }

    [Theory]
    [InlineData("LISTSCRIPTS", 0, FilterState.ForeignActive)]
    [InlineData("GETSCRIPT", 0, FilterState.ForeignActive)]
    [InlineData("CHECKSCRIPT", 0, FilterState.ForeignActive)]
    [InlineData("LISTSCRIPTS", 1, FilterState.ForeignActive)]
    [InlineData("PUTSCRIPT", 0, FilterState.ForeignActive)]
    [InlineData("SETACTIVE", 0, FilterState.ManagedInactive)]
    [InlineData("LISTSCRIPTS", 2, FilterState.Managed)]
    [InlineData("GETSCRIPT", 2, FilterState.Managed)]
    public async Task Losing_the_connection_during_a_take_over_leaves_one_working_script(string command, int number, FilterState expected)
    {
        Activate("sogo", OldScript);
        var foreign = await ReadAsync();
        _mailbox.Interfere = (current, earlier) =>
        {
            if (current == command && earlier == number)
            {
                throw new ManageSieveException(ManageSieveError.Unavailable, "gone");
            }
        };
        var exception = await FailAsync(() => TakeOverAsync(foreign, includePrevious: true));
        Assert.Equal((FilterError.BackendUnavailable, true), (exception.Error, exception.IsRetryable));
        _mailbox.Interfere = null;

        var after = await ReadAsync();
        Assert.Equal(expected, after.State);
        Assert.NotNull(after.ActiveScript);
        if (expected != FilterState.Managed)
        {
            after = await TakeOverAsync(after, includePrevious: null);
        }

        Assert.Equal((FilterState.Managed, true), (after.State, after.PreviousScript!.IsIncluded));
        Assert.Equal(OldScript, _mailbox["sogo"]);
    }

    [Fact]
    public async Task Another_program_can_take_over_and_cowlook_takes_it_back()
    {
        Activate("sogo", OldScript);
        var saved = await ReplaceAsync(OneRule, (await TakeOverAsync(await ReadAsync(), includePrevious: true)).Revision);
        _mailbox.Active = "sogo";
        var inactive = await ReadAsync();
        Assert.Equal(FilterState.ManagedInactive, inactive.State);
        Assert.Equal("One", Assert.Single(inactive.Rules.Rules).Name);
        Assert.Empty(inactive.RedirectTargets);
        Assert.Equal(FilterError.ForeignActiveScript, (await FailAsync(() => ReplaceAsync(OneRule, inactive.Revision))).Error);

        // The script that is known already, or none at all: nothing else changes.
        Assert.Equal(saved.Revision, (await TakeOverAsync(inactive, includePrevious: null)).Revision);
        _mailbox.Active = null;
        Assert.Equal(saved.Revision, (await TakeOverAsync(await ReadAsync(), includePrevious: null)).Revision);

        // A third program's script becomes the previous one.
        Activate("roundcube", OldReply);
        var third = await TakeOverAsync(await ReadAsync(), includePrevious: null);
        Assert.Equal(("roundcube", true), (third.PreviousScript!.Name, third.PreviousScript.IsIncluded));
        Assert.Equal("One", Assert.Single(third.Rules.Rules).Name);
        Assert.Equal((OldScript, OldReply), (_mailbox["sogo"], _mailbox["roundcube"]));
    }

    [Fact]
    public async Task Going_back_activates_the_former_script_and_keeps_the_rules()
    {
        Activate("sogo", OldScript);
        var saved = await ReplaceAsync(OneRule, (await TakeOverAsync(await ReadAsync(), includePrevious: true)).Revision);
        var released = await _provider.ReleaseAsync(saved.Revision, Sample.Context, Token);
        Assert.Equal((FilterState.ManagedInactive, "sogo"), (released.State, _mailbox.Active));
        Assert.Equal("One", Assert.Single(released.Rules.Rules).Name);
        Assert.Equal(saved.Revision, (await TakeOverAsync(released, includePrevious: null)).Revision);

        _mailbox["sogo"] = null;
        var missing = await ReadAsync();
        Assert.True(missing.PreviousScript!.IsMissing);
        Assert.Equal(FilterError.NotFound, (await FailAsync(() => _provider.ReleaseAsync(missing.Revision, Sample.Context, Token))).Error);
        Assert.Equal("cowlook", _mailbox.Active);
    }

    [Fact]
    public async Task Two_automatic_replies_are_refused_and_one_step_solves_it()
    {
        Activate("sogo", OldReply);
        var taken = await TakeOverAsync(await ReadAsync(), includePrevious: true);
        var refused = await FailAsync(() => ApplyAsync(new(Away), taken.Revision));
        Assert.Equal(FilterError.TwoReplies, refused.Error);
        Assert.Equal(ScriptFindings.Vacation, refused.Current!.PreviousScript!.Script!.Findings);

        var solved = await ApplyAsync(new(Away, IncludePrevious: false), taken.Revision);
        Assert.Equal((AutomaticReplyMode.AlwaysEnabled, false), (solved.AutomaticReply.Mode, solved.PreviousScript!.IsIncluded));
        Assert.Equal(FilterError.TwoReplies, (await FailAsync(() => ReplaceAsync(solved.Rules with { IncludePrevious = true }, solved.Revision))).Error);

        // Found later, it is a warning. Other changes stay possible, or the user could not get out of it.
        _mailbox["sogo"] = OldScript;
        var both = await ReplaceAsync(solved.Rules with { IncludePrevious = true }, solved.Revision);
        Assert.Empty(both.Warnings);
        _mailbox["sogo"] = OldReply;
        var later = await ReadAsync();
        Assert.Equal([FilterWarnings.TwoReplies], later.Warnings);
        Assert.Equal([FilterWarnings.TwoReplies], (await ReplaceAsync(OneRule, later.Revision)).Warnings);
        later = await ReadAsync();
        Assert.Empty((await ApplyAsync(new(AutomaticReply.Off), later.Revision)).Warnings);
    }

    [Fact]
    public async Task A_new_text_gets_a_new_handle_and_a_new_period_does_not()
    {
        var first = await ApplyAsync(new(Away with { Subject = "Hello" }), FilterSnapshot.NoScript);
        var number = ReplyNumber();
        Assert.True(number > 30_000_000);
        var later = await ApplyAsync(new(first.AutomaticReply with { Mode = AutomaticReplyMode.Scheduled, End = DateTimeOffset.UtcNow.AddDays(9) }), first.Revision);
        Assert.Equal(number, ReplyNumber());
        later = await ApplyAsync(new(later.AutomaticReply with { Text = "Still away" }), later.Revision);
        Assert.True(ReplyNumber() > number);
        number = ReplyNumber();
        later = await ApplyAsync(new(later.AutomaticReply with { Mode = AutomaticReplyMode.Disabled }), later.Revision);
        Assert.Null(ReplyNumber());
        Assert.Equal("Still away", later.AutomaticReply.Text);
        await ApplyAsync(new(later.AutomaticReply with { Mode = AutomaticReplyMode.AlwaysEnabled }), later.Revision);
        Assert.True(ReplyNumber() > number);
    }

    [Fact]
    public async Task Each_document_has_its_own_version_and_changes_alone()
    {
        var rules = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var reply = await ApplyAsync(new(Away), rules.Revision);
        Assert.Equal((rules.Versions.Rules, rules.Versions.Forwarding), (reply.Versions.Rules, reply.Versions.Forwarding));
        Assert.NotEqual(rules.Versions.AutomaticReply, reply.Versions.AutomaticReply);
        var forwarding = await ApplyAsync(new(Forwarding: new MailForwarding(true, ["b@example.net"])), reply.Revision);
        Assert.Equal((rules.Versions.Rules, reply.Versions.AutomaticReply), (forwarding.Versions.Rules, forwarding.Versions.AutomaticReply));
        Assert.Equal([new RedirectTarget("b@example.net", RedirectSource.Forwarding)], forwarding.RedirectTargets);
        Assert.Equal("Away", forwarding.AutomaticReply.Text);
        Assert.Equal("One", Assert.Single(forwarding.Rules.Rules).Name);
    }

    [Fact]
    public async Task The_script_follows_folders_addresses_and_the_identity()
    {
        var rule = OneRule.Rules[0] with { Conditions = [new RecipientIsMeCondition(RecipientScope.To)] };
        var saved = await ApplyAsync(new(Away), (await ReplaceAsync(new([rule], true), FilterSnapshot.NoScript)).Revision);
        Assert.Empty(saved.Warnings);
        foreach (var (context, expected) in new[]
        {
            (Sample.Context with { Folders = new Dictionary<FolderId, string>(Sample.Context.Folders) { [Sample.Newsletters] = "Lists/News" } }, "fileinto \"Lists/News\";"),
            (Sample.Context with { OwnAddresses = Sample.Context.OwnAddresses with { Addresses = ["office@example.org"] } }, "\"office@example.org\""),
            (Sample.Context with { Sender = new ReplySender("a.schmidt@example.org", "A. Schmidt") }, "<a.schmidt@example.org>")
        })
        {
            Assert.DoesNotContain(expected, _mailbox["cowlook"], StringComparison.Ordinal);
            var number = ReplyNumber();
            var outdated = await _provider.ReadAsync(context, Token);
            Assert.Equal([FilterWarnings.RegenerationPending], outdated.Warnings);
            var updated = await _provider.ReplaceRulesAsync(outdated.Rules, outdated.Revision, context, Token);
            Assert.Empty(updated.Warnings);
            Assert.Contains(expected, _mailbox["cowlook"], StringComparison.Ordinal);
            Assert.Equal(number, ReplyNumber());
            await _provider.ReplaceRulesAsync(updated.Rules, updated.Revision, Sample.Context, Token);
        }

        // The order in which aliases are listed means nothing.
        var reordered = Sample.Context with { OwnAddresses = Sample.Context.OwnAddresses with { Addresses = ["A.Schmidt@EXAMPLE.org", "anna@example.org"] } };
        Assert.DoesNotContain(FilterWarnings.TwoReplies, (await _provider.ReadAsync(reordered, Token)).Warnings);
        var folders = Sample.Context.Folders.Where(folder => folder.Key != Sample.Newsletters).ToDictionary();
        var missing = await _provider.ReadAsync(Sample.Context with { Folders = folders }, Token);
        Assert.Equal(FilterWarnings.MissingFolder, Assert.Single(missing.RuleWarnings).Code);
        Assert.Empty(missing.Warnings);
        folders[Sample.Newsletters] = "News\r\nstop;";
        Assert.Equal(FilterWarnings.MissingFolder, Assert.Single((await _provider.ReadAsync(Sample.Context with { Folders = folders }, Token)).RuleWarnings).Code);
        Assert.Contains("fileinto \"Newsletters\"", _mailbox["cowlook"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sender_that_is_not_the_users_own_address_is_not_used()
    {
        await _provider.ApplyAsync(new(Away), FilterSnapshot.NoScript, Sample.Context with { Sender = new ReplySender("ceo@other.example", "Boss") }, Token);
        Assert.Contains(":from \"\\\"Boss\\\" <anna@example.org>\"", _mailbox["cowlook"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_previous_version_can_be_restored_and_restored_again()
    {
        var first = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var second = await ReplaceAsync(RuleSet.Empty, first.Revision);
        var back = await _provider.RestoreAsync(new(RestoreKind.PreviousVersion, second.ReplacedScript), second.Revision, Sample.Context, Token);
        Assert.Equal(first.Versions, back.Versions);
        Assert.Equal(first.Rules.Rules[0].Id, back.Rules.Rules[0].Id);
        var again = await _provider.RestoreAsync(new(RestoreKind.PreviousVersion, back.ReplacedScript), back.Revision, Sample.Context, Token);
        Assert.Equal(second.Versions, again.Versions);

        foreach (var useless in new StoredScript?[] { null, new(back.CowlookScript!.Content, WrittenByCowlook: false), new("keep;"u8.ToArray(), WrittenByCowlook: true) })
        {
            Assert.Equal(FilterError.NotFound,
                (await FailAsync(() => _provider.RestoreAsync(new(RestoreKind.PreviousVersion, useless), again.Revision, Sample.Context, Token))).Error);
        }
    }

    [Fact]
    public async Task Restoring_obeys_the_policy_of_today()
    {
        var rule = OneRule.Rules[0] with { Actions = [new RedirectToAction(["b@other.example"])] };
        var first = await ReplaceAsync(new([rule], true), FilterSnapshot.NoScript);
        var second = await ReplaceAsync(RuleSet.Empty, first.Revision);
        var strict = Sample.Context with { RedirectPolicy = new RedirectPolicy([]) };
        var refused = await FailAsync(() => _provider.RestoreAsync(new(RestoreKind.PreviousVersion, second.ReplacedScript), second.Revision, strict, Token));
        Assert.Equal((FilterError.PolicyViolation, first.Rules.Rules[0].Id), (refused.Error, Assert.Single(refused.Issues).ItemId));

        // A target that was there stays with a warning. One that somebody wrote into the script does not get in.
        await ReplaceAsync(first.Rules, second.Revision);
        var stored = new StoredScript(Encoding.UTF8.GetBytes(_mailbox["cowlook"]!), WrittenByCowlook: true);
        _mailbox["cowlook"] += "# x\r\n";
        var changed = await ReadAsync();
        var repaired = await _provider.RestoreAsync(new(RestoreKind.LastVersion, stored), changed.Revision, strict, Token);
        Assert.Equal(FilterWarnings.PolicyViolation, Assert.Single(repaired.RuleWarnings).Code);
        _mailbox["cowlook"] = _mailbox["cowlook"]!.Replace("b@other.example", "evil@other.example", StringComparison.Ordinal);
        changed = await ReadAsync();
        Assert.Equal(FilterState.ModifiedExternally, changed.State);
        Assert.Equal(FilterError.PolicyViolation,
            (await FailAsync(() => _provider.RestoreAsync(new(RestoreKind.LastVersion, stored), changed.Revision, strict, Token))).Error);
    }

    [Fact]
    public async Task An_unreadable_script_is_repaired_from_the_stored_copy_or_starts_empty()
    {
        var saved = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var stored = new StoredScript(saved.CowlookScript!.Content, WrittenByCowlook: true);
        Activate("cowlook", OldScript);
        var broken = await ReadAsync();
        Assert.Equal(FilterState.ModifiedExternally, broken.State);
        Assert.Equal(saved.Revision, (await _provider.RestoreAsync(new(RestoreKind.LastVersion, stored), broken.Revision, Sample.Context, Token)).Revision);
        Activate("cowlook", OldScript);
        Assert.Empty((await _provider.RestoreAsync(new(RestoreKind.LastVersion, null), broken.Revision, Sample.Context, Token)).Rules.Rules);

        _mailbox["cowlook"] = OldScript;
        Activate("sogo", OldReply);
        var inactive = await ReadAsync();
        Assert.Equal((FilterState.ManagedInactive, FilterWarnings.UnreadableScript), (inactive.State, Assert.Single(inactive.Warnings)));
        var taken = await _provider.ActivateAsync(new(inactive.ActiveScript!.Reference) { Fallback = stored }, Sample.Context, Token);
        Assert.Equal(("One", "sogo"), (Assert.Single(taken.Rules.Rules).Name, taken.PreviousScript!.Name));
    }

    [Fact]
    public async Task What_the_server_refuses_leads_to_the_rule()
    {
        var saved = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var line = saved.CowlookScript!.ToText().Split("\r\n").Index().First(entry => entry.Item.StartsWith("  fileinto", StringComparison.Ordinal)).Index + 1;
        var account = new FilterAccount(AccountId.New(), new("mail.example.org", 4190), _ => throw new InvalidOperationException());
        var provider = new SieveFilterProvider(account, async (options, token) => new Refusing(
            await _mailbox.ConnectAsync(options, token), $"line {line}: error: no such thing.\r\nerror: validation failed.\r\n"),
            ManageSieveLimits.Default, new SemaphoreSlim(1), TimeProvider.System, NullLogger.Instance);
        var changed = saved.Rules with { Rules = [saved.Rules.Rules[0] with { Enabled = true, StopProcessing = false }] };
        var exception = await FailAsync(() => provider.ReplaceRulesAsync(changed, saved.Revision, Sample.Context, Token));
        Assert.Equal((FilterError.ScriptRejected, line, saved.Rules.Rules[0].Id), (exception.Error, exception.Line, exception.RuleId));
        Assert.EndsWith("validation failed.", exception.ServerText, StringComparison.Ordinal);
        Assert.Equal(saved.CowlookScript.ToText(), _mailbox["cowlook"]);
    }

    [Fact]
    public async Task Limits_of_the_server_are_checked_before_anything_is_sent()
    {
        _mailbox.Capabilities = _mailbox.Capabilities with { MaxRedirects = 2 };
        var rule = OneRule.Rules[0] with { Actions = [new RedirectToAction(["a@example.net", "b@example.net"])] };
        var saved = await ReplaceAsync(new([rule], true), FilterSnapshot.NoScript);
        Assert.Equal(2, Capabilities.MaxRecipientsPerRule);
        var error = await FailAsync(() => ApplyAsync(new(Forwarding: new MailForwarding(true, ["c@example.net"])), saved.Revision));
        Assert.Equal(FilterError.LimitExceeded, error.Error);

        var values = Enumerable.Range(0, 100).Select(index => $"{index}{new string('ä', 990)}").ToArray();
        var huge = Enumerable.Range(0, 5).Select(_ => OneRule.Rules[0] with { Conditions = [new SubjectCondition(values)] });
        error = await FailAsync(() => ReplaceAsync(new([.. huge], true), saved.Revision));
        Assert.Equal(FilterError.LimitExceeded, error.Error);

        _mailbox.Capabilities = _mailbox.Capabilities with { Extensions = new HashSet<string> { "fileinto" } };
        error = await FailAsync(() => ApplyAsync(new(Away), saved.Revision));
        Assert.Equal((FilterError.Unsupported, "/mode"), (error.Error, Assert.Single(error.Issues).Pointer));
        Assert.Equal(saved.Revision, (await ReadAsync()).Revision);
        Assert.Equal(FilterWarnings.UnsupportedOnServer, Assert.Single((await ReadAsync()).RuleWarnings).Code);
    }

    [Fact]
    public async Task A_script_that_is_just_being_rewritten_is_read_again()
    {
        Activate("sogo", OldScript);
        await TakeOverAsync(await ReadAsync(), includePrevious: true);
        _mailbox.Interfere = (command, earlier) =>
        {
            if (command == "GETSCRIPT")
            {
                // SOGo deletes its script before it writes the new one.
                _mailbox["sogo"] = null;
            }
        };
        var snapshot = await ReadAsync();
        Assert.Equal(FilterState.Managed, snapshot.State);
        Assert.True(snapshot.PreviousScript!.IsMissing);
    }

    [Fact]
    public async Task Previous_scripts_with_strange_names_are_included_or_refused_but_never_harmful()
    {
        Activate("my \"best\" \\ script; stop;", OldScript);
        await TakeOverAsync(await ReadAsync(), includePrevious: true);
        Assert.EndsWith("include :personal :optional \"my \\\"best\\\" \\\\ script; stop;\";\r\n", _mailbox["cowlook"], StringComparison.Ordinal);

        Activate("a${b}", OldScript);
        var foreign = await ReadAsync();
        Assert.Equal(FilterError.Unsupported, (await FailAsync(() => TakeOverAsync(foreign, includePrevious: true))).Error);
        Assert.Equal("a${b}", _mailbox.Active);
        Assert.False((await TakeOverAsync(foreign, includePrevious: false)).PreviousScript!.IsIncluded);
    }

    [Fact]
    public async Task Operations_of_an_account_run_one_after_the_other()
    {
        var saved = await ReplaceAsync(OneRule, FilterSnapshot.NoScript);
        var running = 0;
        _mailbox.Interfere = (command, _) =>
        {
            if (command == "CONNECT")
            {
                Assert.Equal(1, Interlocked.Increment(ref running));
                Thread.Sleep(20);
                Interlocked.Decrement(ref running);
            }
        };
        var reads = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(ReadAsync)));
        Assert.All(reads, read => Assert.Equal(saved.Revision, read.Revision));
        Assert.Equal(9, _mailbox.Connections);
    }

    [Fact]
    public async Task Errors_of_the_connection_become_errors_of_the_filter()
    {
        foreach (var (error, expected) in new[]
        {
            (ManageSieveError.AuthenticationFailed, FilterError.AuthenticationDenied),
            (ManageSieveError.Insecure, FilterError.BackendUnavailable),
            (ManageSieveError.Protocol, FilterError.BackendUnavailable),
            (ManageSieveError.Quota, FilterError.QuotaExceeded),
            (ManageSieveError.Refused, FilterError.ProviderError)
        })
        {
            _mailbox.Interfere = (_, _) => throw new ManageSieveException(error, "message", "server text");
            var exception = await FailAsync(ReadAsync);
            Assert.Equal((expected, "server text"), (exception.Error, exception.ServerText));
        }
    }

    [Fact]
    public void The_library_is_registered_with_one_call()
    {
        var server = new BackEndOptions("mailcow", "mailcow", "mailcow", "mail.example.org", new("https://mail.example.org/"), null, null, new("", new("", ""), new("", ""), "label"),
            new(new("mail.example.org", 993), 400), new("mail.example.org", 465), new(true, false, false), new(new("mail.example.org", 4190)));
        var service = Assert.Single(new ServiceCollection().AddCowlookSieve(new(server, [])), entry => entry.ServiceType == typeof(IFilterProviderFactory));
        Assert.Equal(typeof(SieveFilterProviderFactory), service.ImplementationType);
        var account = new FilterAccount(AccountId.New(), new("mail.example.org", 4190), _ => throw new InvalidOperationException());
        var providers = new SieveFilterProviderFactory(TimeProvider.System, NullLogger<SieveFilterProvider>.Instance).Create(account);
        Assert.Same(providers.Rules, providers.MailboxSettings);
        Assert.False(providers.MailboxSettings.Capabilities.AutomaticReply);
        Assert.Equal(["SieveServiceCollectionExtensions"], typeof(SieveServiceCollectionExtensions).Assembly.GetExportedTypes().Select(type => type.Name));
        Assert.DoesNotContain("secret", new FilterCredential("anna", "secret").ToString(), StringComparison.Ordinal);
    }

    private int? ReplyNumber() => System.Text.RegularExpressions.Regex.Match(_mailbox["cowlook"]!, ":handle \"cowlook-([0-9]+)\"") is { Success: true } match
        ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
        : null;

    private void Activate(string name, string content)
    {
        _mailbox[name] = content;
        _mailbox.Active = name;
    }

    private Task<FilterSnapshot> ReadAsync() => _provider.ReadAsync(Sample.Context, Token);

    private Task<FilterSnapshot> ReplaceAsync(RuleSet rules, string revision) => _provider.ReplaceRulesAsync(rules, revision, Sample.Context, Token);

    private Task<FilterSnapshot> ApplyAsync(MailboxSettingsChange change, string revision) => _provider.ApplyAsync(change, revision, Sample.Context, Token);

    private Task<FilterSnapshot> TakeOverAsync(FilterSnapshot seen, bool? includePrevious) =>
        _provider.ActivateAsync(new ActivationRequest(seen.ActiveScript?.Reference, includePrevious), Sample.Context, Token);

    private static Task<FilterException> FailAsync(Func<Task<FilterSnapshot>> action) => Assert.ThrowsAsync<FilterException>(action);

    /// <summary>A server that does not like the script.</summary>
    private sealed class Refusing(IManageSieveClient inner, string text) : IManageSieveClient
    {
        public ManageSieveCapabilities Capabilities => inner.Capabilities;

        public Task<IReadOnlyList<SieveScriptInfo>> ListScriptsAsync(CancellationToken cancellationToken) => inner.ListScriptsAsync(cancellationToken);

        public Task<ReadOnlyMemory<byte>> GetScriptAsync(string name, CancellationToken cancellationToken) => inner.GetScriptAsync(name, cancellationToken);

        public Task<bool> HaveSpaceAsync(string name, long size, CancellationToken cancellationToken) => inner.HaveSpaceAsync(name, size, cancellationToken);

        public Task<SieveCheckResult> CheckScriptAsync(ReadOnlyMemory<byte> script, CancellationToken cancellationToken) =>
            Task.FromResult(new SieveCheckResult(IsAccepted: false, text));

        public Task<SieveCheckResult> PutScriptAsync(string name, ReadOnlyMemory<byte> script, CancellationToken cancellationToken) =>
            inner.PutScriptAsync(name, script, cancellationToken);

        public Task SetActiveAsync(string name, CancellationToken cancellationToken) => inner.SetActiveAsync(name, cancellationToken);

        public Task RenameScriptAsync(string name, string newName, CancellationToken cancellationToken) => inner.RenameScriptAsync(name, newName, cancellationToken);

        public Task DeleteScriptAsync(string name, CancellationToken cancellationToken) => inner.DeleteScriptAsync(name, cancellationToken);

        public Task LogoutAsync() => inner.LogoutAsync();

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
