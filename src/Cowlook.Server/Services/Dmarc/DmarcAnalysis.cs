using Cowlook.Contracts;
using Cowlook.Core.Dmarc;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>Makes numbers and advice of reports. It knows nothing but these, so what it says can be checked with them.</summary>
internal static class DmarcAnalysis
{
    private const int MaxSources = 100, MaxReports = 50, LongPeriod = 92, Week = 7;

    /// <summary>Fewer can be a mistake of a reporter or somebody who tries something.</summary>
    private const int Few = 5;

    /// <summary>Reports come once a day, and some reporters take their time.</summary>
    private const int SilentDays = 4;

    /// <summary>So long everything has to be in order before a stricter policy is recommended.</summary>
    private const int DaysOfProof = 14, MessagesOfProof = 20;

    private static readonly string[] Levels = ["problem", "warning", "hint"];

    /// <param name="today">In UTC, as the days of reports are.</param>
    public static DmarcOverview Create(DmarcMailboxDto? mailbox, int reportCount, IReadOnlyList<string> domains, string domain, int days, IReadOnlyList<DmarcReportDto> reports, IReadOnlyList<DmarcRowDto> rows,
        DmarcRecordState record, IReadOnlyDictionary<string, string> hosts, DateOnly today)
    {
        var sources = ListSources(domain, rows, hosts);
        return new(mailbox is null ? null : new(mailbox.Address, mailbox.AfterReading, mailbox.LastRunAt, reportCount), domains, domain, days, Sum(rows.Select(row => row.Record)), CreateTimeline(rows, days, today), [.. sources.Take(MaxSources)],
            [.. reports.Take(MaxReports).Select(report => new DmarcReportSummary(report.Reporter, report.Begin, report.End, report.Messages, report.Failed, report.IsVerified))],
            mailbox is null ? [] : ListWarnings(mailbox, reports, rows, sources, record, today), record);
    }

    /// <summary>Most reports are about a day in UTC, and some about one that began an hour earlier. The middle is right for both.</summary>
    public static DateOnly DayOf(DateTimeOffset begin, DateTimeOffset end) => DateOnly.FromDateTime((begin + ((end - begin) / 2)).UtcDateTime);

    private static DmarcTotals Sum(IEnumerable<DmarcRecord> records)
    {
        long messages = 0, passed = 0, quarantined = 0, rejected = 0;
        foreach (var record in records)
        {
            messages += record.Count;
            passed += Passes(record) ? record.Count : 0;
            quarantined += record.Disposition == "quarantine" ? record.Count : 0;
            rejected += record.Disposition == "reject" ? record.Count : 0;
        }

        return new(messages, passed, messages - passed, quarantined, rejected);
    }

    private static bool Passes(DmarcRecord record) => record.IsDkimAligned || record.IsSpfAligned;

    private static DmarcSpan[] CreateTimeline(IReadOnlyList<DmarcRowDto> rows, int days, DateOnly today)
    {
        var step = days > LongPeriod ? Week : 1;
        var first = today.AddDays(-(((days + step - 1) / step) * step) + 1);
        var spans = Enumerable.Range(0, (today.DayNumber - first.DayNumber + step) / step).Select(index => new DmarcSpan(first.AddDays(index * step), step, 0, 0)).ToArray();
        foreach (var row in rows)
        {
            var index = (DayOf(row.Begin, row.End).DayNumber - first.DayNumber) / step;
            if (index >= 0 && index < spans.Length)
            {
                spans[index] = Passes(row.Record) ? spans[index] with { Passed = spans[index].Passed + row.Record.Count } : spans[index] with { Failed = spans[index].Failed + row.Record.Count };
            }
        }

        return spans;
    }

    private static DmarcSource[] ListSources(string domain, IReadOnlyList<DmarcRowDto> rows, IReadOnlyDictionary<string, string> hosts) =>
    [
        .. rows.GroupBy(row => row.Record.Source.ToString()).Select(group =>
        {
            var totals = Sum(group.Select(row => row.Record));
            var (kind, identity) = Judge(domain, [.. group.Select(row => row.Record)], totals);
            return new DmarcSource(group.Key, hosts.GetValueOrDefault(group.Key), kind, totals.Messages, totals.Passed, group.Where(row => row.Record.IsDkimAligned).Sum(row => row.Record.Count),
                group.Where(row => row.Record.IsSpfAligned).Sum(row => row.Record.Count), totals.Quarantined, totals.Rejected, identity, group.Max(row => DayOf(row.Begin, row.End)));
        }).OrderByDescending(source => source.Messages).ThenBy(source => source.Address, StringComparer.Ordinal)
    ];

    private static (string Kind, string? Identity) Judge(string domain, IReadOnlyList<DmarcRecord> records, DmarcTotals totals)
    {
        if (totals.Passed > 0)
        {
            return ("passes", null);
        }

        // Who passes the check of another domain says at least who it is.
        var other = records.Where(record => record.DkimResult == "pass" || record.SpfResult == "pass").OrderByDescending(record => record.Count)
            .Select(record => record.DkimResult == "pass" ? record.DkimDomain : record.SpfDomain).FirstOrDefault(name => name is not null);

        // There is a signature of the domain, and something on the way has changed the message. A stranger could write one as well, but would gain nothing by it.
        var isForwarded = other is not null && records.Any(record => record.Override is "mailing_list" or "trusted_forwarder" or "forwarded" || (record.DkimResult == "fail" && record.DkimDomain is { } signer && DmarcDomains.AreRelated(signer, domain)));
        return isForwarded ? ("forwards", other) : other is not null ? ("unaligned", other) : ("unknown", null);
    }

    private static DmarcWarning[] ListWarnings(DmarcMailboxDto mailbox, IReadOnlyList<DmarcReportDto> reports, IReadOnlyList<DmarcRowDto> rows, DmarcSource[] sources, DmarcRecordState record, DateOnly today)
    {
        var warnings = new List<DmarcWarning>();
        void Add(bool applies, string level, string code, string? subject = null, long count = 0, string? detail = null)
        {
            if (applies)
            {
                warnings.Add(new(code, level, subject, count, detail));
            }
        }

        Add(record.State == "missing", "problem", "recordMissing", record.Name);
        Add(record.State == "addressMissing", "problem", "addressMissing", record.Name, detail: mailbox.Address);
        Add(record.State == "notAuthorized", "problem", "notAuthorized", record.WantedName);

        var verified = reports.Where(report => report.IsVerified).ToArray();
        if (verified is [var latest, ..])
        {
            var silence = today.DayNumber - DayOf(latest.Begin, latest.End).DayNumber;
            Add(silence >= SilentDays, "warning", "silence", count: silence);
            WarnAboutSenders(rows, sources, latest.Policy, today, Add);
            AdviseOnPolicy(verified, sources, latest.Policy, Add);
        }

        var forged = reports.Count(report => !report.IsVerified);
        Add(forged > 0, "hint", "forgedReports", count: forged);
        Add(mailbox.Unreadable > 0, "hint", "unreadable", mailbox.Address, mailbox.Unreadable);
        return [.. warnings.OrderBy(warning => Array.IndexOf(Levels, warning.Level)).ThenByDescending(warning => warning.Count)];
    }

    private static void WarnAboutSenders(IReadOnlyList<DmarcRowDto> rows, DmarcSource[] sources, DmarcPolicy policy, DateOnly today, Action<bool, string, string, string?, long, string?> add)
    {
        // What was right before and is wrong now is a broken server of one's own. Only the last days count, so that the warning ends when it is repaired.
        var recent = rows.Where(row => DayOf(row.Begin, row.End) > today.AddDays(-Week)).ToLookup(row => row.Record.Source.ToString(), row => row.Record);
        foreach (var source in sources)
        {
            var name = source.Host ?? source.Address;
            var now = Sum(recent[source.Address]);
            switch (source.Kind)
            {
                case "passes":
                    add(now.Failed >= Few && now.Failed * 5 > now.Messages, "problem", "ownMailFails", name, now.Failed, null);
                    add(source.Messages >= Few && source.DkimPassed * 10 < source.Passed, "warning", "dkimMissing", name, source.Messages, null);
                    add(source.Messages >= Few && IsMissingInSpf(rows, source), "warning", "spfMissing", name, source.Messages, source.Address);
                    break;
                case "unaligned":
                    add(source.Messages >= Few, "warning", "unaligned", name, source.Messages, source.Identity);
                    break;
            }
        }

        var unknown = sources.Where(source => source.Kind == "unknown").ToArray();
        add(unknown.Length > 0, policy.Policy == "none" ? "warning" : "hint", "unknownSenders", policy.Policy, unknown.Sum(source => source.Messages), $"{unknown.Length}");
    }

    /// <summary>It uses a return address of the domain, and the domain does not name it. With a return address of its own, as services have, that says nothing.</summary>
    private static bool IsMissingInSpf(IReadOnlyList<DmarcRowDto> rows, DmarcSource source) => source.SpfPassed == 0 && rows.Select(row => row.Record)
        .Any(record => record.Source.ToString() == source.Address && record.IsDkimAligned && record.SpfResult is "fail" or "softfail" or "neutral" or "none" && record.SpfDomain is { } checkedDomain && DmarcDomains.AreRelated(checkedDomain, record.HeaderFrom));

    private static void AdviseOnPolicy(DmarcReportDto[] reports, DmarcSource[] sources, DmarcPolicy policy, Action<bool, string, string, string?, long, string?> add)
    {
        add(policy.Policy != "none" && (policy.IsTesting || policy.Percent < 100), "hint", "testing", policy.Policy, policy.Percent, null);

        // Strangers are whom the policy is for. Everybody else would be hit by it.
        var honest = sources.Where(source => source.Kind != "unknown").ToArray();
        var (messages, failed) = (honest.Sum(source => source.Messages), honest.Sum(source => source.Messages - source.Passed));
        var period = reports.Select(report => DayOf(report.Begin, report.End)).Distinct().Count();
        add(policy is { Policy: "none" or "quarantine", IsTesting: false, Percent: 100 } && period >= DaysOfProof && messages >= MessagesOfProof && failed * 50 <= messages, "hint", "canBeStricter", policy.Policy, period,
            policy.Policy == "none" ? "quarantine" : "reject");
    }
}
