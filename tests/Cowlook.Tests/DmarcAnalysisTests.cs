using System.Net;
using Cowlook.Contracts;
using Cowlook.Core.Dmarc;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Dmarc;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Advice that is wrong can cost somebody their mail, so every piece has a case in which it is given and one in which it is not.</summary>
public sealed class DmarcAnalysisTests
{
    private const string Own = "192.0.2.10", Service = "198.51.100.20", List = "203.0.113.30", Stranger = "203.0.113.66";
    private static readonly DateOnly Today = new(2027, 1, 20);
    private static readonly DmarcRecord Good = new(IPAddress.Parse(Own), 10, "none", true, true, "example.org", "example.org", "dkim", "pass", "example.org", "pass");
    private static readonly DmarcRecord Foreign = new(IPAddress.Parse(Service), 6, "none", false, false, "example.org", "news.example", "s1", "pass", "news.example", "pass");
    private static readonly DmarcRecord Spoofed = new(IPAddress.Parse(Stranger), 7, "reject", false, false, "example.org", SpfDomain: "example.org", SpfResult: "fail");

    private static readonly DmarcRecord Forwarded = new(IPAddress.Parse(List), 8, "none", false, false, "example.org", "example.org", "dkim", "fail", "list.example", "pass", "mailing_list");

    [Fact]
    public void Numbers_and_senders_say_what_the_reports_say()
    {
        var overview = Create([(1, Good), (1, Spoofed), (2, Good), (2, Foreign), (3, Forwarded)], hosts: new() { [Own] = "mail.example.org" });
        Assert.Equal(new DmarcTotals(41, 20, 21, 0, 7), overview.Totals);
        Assert.Equal([(Own, "mail.example.org", "passes", 20, null), (List, null, "forwards", 8, "list.example"), (Stranger, null, "unknown", 7, null), (Service, null, "unaligned", 6, "news.example")],
            overview.Sources.Select(source => (source.Address, source.Host, source.Kind, source.Messages, source.Identity)));
        Assert.Equal(30, overview.Timeline.Count);
        Assert.Equal((Today, 0L, 0L), (overview.Timeline[^1].Begin, overview.Timeline[^1].Passed, overview.Timeline[^1].Failed));
        Assert.Equal((Today.AddDays(-2), 10L, 6L), (overview.Timeline[^3].Begin, overview.Timeline[^3].Passed, overview.Timeline[^3].Failed));
    }

    [Fact]
    public void A_year_is_shown_in_weeks_and_loses_nothing()
    {
        var overview = Create([(1, Good), (200, Good), (364, Good)], days: 365);
        Assert.Equal((53, 30L), (overview.Timeline.Count, overview.Timeline.Sum(span => span.Passed)));
        Assert.All(overview.Timeline, span => Assert.Equal(7, span.Days));
        Assert.Equal(Today, overview.Timeline[^1].Begin.AddDays(6));
    }

    [Fact]
    public void An_own_server_that_fails_since_yesterday_is_a_problem_until_it_is_repaired()
    {
        var broken = Good with { Count = 9, IsDkimAligned = false, IsSpfAligned = false, DkimResult = "fail", SpfResult = "fail" };
        Assert.Equal([("ownMailFails", "problem", 9L)], Warnings([(10, Good), (1, broken), (1, Good)], "ownMailFails"));
        Assert.Empty(Warnings([(12, broken), (12, Good), (1, Good)], "ownMailFails"));

        // A few of many get lost on the way everywhere.
        Assert.Empty(Warnings([(1, broken), (1, Good with { Count = 500 })], "ownMailFails"));
    }

    [Fact]
    public void A_server_without_a_signature_or_without_a_place_in_spf_is_named()
    {
        Assert.Equal([("dkimMissing", "warning", 10L)], Warnings([(1, Good with { IsDkimAligned = false, DkimDomain = null, DkimResult = "none" })], "dkimMissing", "spfMissing"));
        Assert.Equal([("spfMissing", "warning", 10L)], Warnings([(1, Good with { IsSpfAligned = false, SpfResult = "softfail" })], "dkimMissing", "spfMissing"));

        // A service with a return address of its own needs no place in it.
        Assert.Empty(Warnings([(1, Good with { IsSpfAligned = false, SpfDomain = "bounces.news.example", SpfResult = "pass" })], "dkimMissing", "spfMissing"));
    }

    [Fact]
    public void Services_and_strangers_are_told_apart()
    {
        Assert.Equal([("unaligned", "warning", 6L), ("unknownSenders", "hint", 7L)], Warnings([(1, Good), (1, Foreign), (1, Spoofed), (1, Forwarded)], "unaligned", "unknownSenders"));
        Assert.Equal([("unknownSenders", "warning", 7L)], Warnings([(1, Good), (1, Spoofed with { Disposition = "none" })], policy: new("example.org", "none"), codes: ["unknownSenders"]));
    }

    [Fact]
    public void A_stricter_policy_is_recommended_only_after_two_weeks_in_order()
    {
        var fortnight = Enumerable.Range(1, 15).Select(ago => (ago, Good)).ToArray();
        var none = new DmarcPolicy("example.org", "none");
        var warning = Assert.Single(Create(fortnight, policy: none).Warnings, warning => warning.Code == "canBeStricter");
        Assert.Equal(("none", "quarantine", "hint"), (warning.Subject, warning.Detail, warning.Level));
        Assert.Equal("reject", Assert.Single(Create(fortnight).Warnings, entry => entry.Code == "canBeStricter").Detail);
        Assert.DoesNotContain(Create(fortnight, policy: new("example.org", "reject")).Warnings, entry => entry.Code == "canBeStricter");
        Assert.DoesNotContain(Create([.. fortnight[..10]], policy: none).Warnings, entry => entry.Code == "canBeStricter");

        // A newsletter that would be hit speaks against it, and a stranger who would be hit does not.
        Assert.DoesNotContain(Create([.. fortnight, (1, Foreign)], policy: none).Warnings, entry => entry.Code == "canBeStricter");
        Assert.Contains(Create([.. fortnight, (1, Spoofed)], policy: none).Warnings, entry => entry.Code == "canBeStricter");
        Assert.Contains(Create(fortnight, policy: new("example.org", "quarantine", Percent: 20)).Warnings, entry => entry is { Code: "testing", Count: 20 });
    }

    [Fact]
    public void Silence_and_what_is_wrong_in_the_dns_come_first()
    {
        var late = Create([(9, Good)], record: new("addressMissing", "_dmarc.example.org", "v=DMARC1; p=none"));
        Assert.Equal(["addressMissing", "silence"], late.Warnings.Select(warning => warning.Code));
        Assert.Equal(9, late.Warnings[1].Count);
        Assert.Empty(Create([(2, Good)]).Warnings);
        Assert.Equal(["recordMissing"], Create([], record: new("missing", "_dmarc.example.org", null)).Warnings.Select(warning => warning.Code));
    }

    [Fact]
    public void A_forged_report_is_named_and_says_nothing()
    {
        var overview = Create([(1, Good)], forged: 2, unreadable: 3);
        Assert.Equal([("unreadable", 3L), ("forgedReports", 2L)], overview.Warnings.Select(warning => (warning.Code, warning.Count)));
        Assert.Equal((10, 3), (overview.Totals.Messages, overview.Reports.Count));
    }

    private static IEnumerable<(string, string, long)> Warnings((int, DmarcRecord)[] rows, params string[] codes) => Warnings(rows, null, codes);

    private static IEnumerable<(string, string, long)> Warnings((int, DmarcRecord)[] rows, DmarcPolicy? policy, string[] codes) =>
        Create(rows, policy: policy).Warnings.Where(warning => codes.Contains(warning.Code)).Select(warning => (warning.Code, warning.Level, warning.Count));

    private static DmarcOverview Create((int DaysAgo, DmarcRecord Record)[] rows, int days = 30, DmarcPolicy? policy = null, DmarcRecordState? record = null, Dictionary<string, string>? hosts = null, int forged = 0, int unreadable = 0)
    {
        var account = new AccountScope(PrincipalId.New(), AccountId.New());
        var mailbox = new DmarcMailboxDto(account, "dmarc@example.org", "keep", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, Unreadable: unreadable);
        DmarcReportDto Report(int ago, bool isVerified) => new(Guid.CreateVersion7(), "Receiver", Begin(ago), Begin(ago).AddDays(1).AddSeconds(-1), policy ?? new("example.org", "quarantine"), Begin(ago), isVerified, 1, 0);
        return DmarcAnalysis.Create(mailbox, rows.Length, ["example.org"], "example.org", days,
            [.. rows.Select(row => row.DaysAgo).Distinct().Order().Select(ago => Report(ago, isVerified: true)), .. Enumerable.Range(0, forged).Select(_ => Report(1, isVerified: false))],
            [.. rows.Select(row => new DmarcRowDto(Begin(row.DaysAgo), Begin(row.DaysAgo).AddDays(1).AddSeconds(-1), row.Record))], record ?? new("ok", "_dmarc.example.org", "v=DMARC1"), hosts ?? [], Today);
    }

    private static DateTimeOffset Begin(int daysAgo) => new(Today.AddDays(-daysAgo), TimeOnly.MinValue, TimeSpan.Zero);
}
