using System.Linq.Expressions;
using Cowlook.Core.Dmarc;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class DmarcRepository(CowlookDbContext database) : IDmarcRepository
{
    /// <summary>Anybody can send reports about a domain of their own. Who sends very many must not fill the memory of the server. Nobody has so many otherwise.</summary>
    private const int MaxReports = 5000, MaxRows = 50_000;

    private static readonly Expression<Func<DmarcMailboxEntity, DmarcMailboxDto>> ToDto = row => new DmarcMailboxDto(new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)),
        row.Address, row.AfterReading, row.CreatedAt, row.LastRunAt, row.LastMessageId == null ? null : new MessageId(row.LastMessageId.Value), row.Unreadable);

    public Task<DmarcMailboxDto?> FindMailboxAsync(AccountScope scope, CancellationToken cancellationToken) => MailboxOf(scope).Select(ToDto).FirstOrDefaultAsync(cancellationToken);

    public async Task PutMailboxAsync(DmarcMailboxDto mailbox, CancellationToken cancellationToken)
    {
        if (await MailboxOf(mailbox.Account).AsTracking().FirstOrDefaultAsync(cancellationToken) is not { } row)
        {
            database.DmarcMailboxes.Add(new() { AccountId = mailbox.Account.AccountId.Value, Address = mailbox.Address, AfterReading = mailbox.AfterReading, CreatedAt = mailbox.CreatedAt });
            return;
        }

        if (row.Address != mailbox.Address)
        {
            (row.LastRunAt, row.LastMessageId, row.Unreadable) = (null, null, 0);
        }

        (row.Address, row.AfterReading) = (mailbox.Address, mailbox.AfterReading);
    }

    public async Task DeleteMailboxAsync(AccountScope scope, CancellationToken cancellationToken)
    {
        await MailboxOf(scope).ExecuteDeleteAsync(cancellationToken);
        await ReportsOf(scope).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DmarcMailboxDto>> ListMailboxesAsync(CancellationToken cancellationToken) =>
        await database.DmarcMailboxes.Unscoped("where the server looks for DMARC reports").OrderBy(row => row.LastRunAt).Select(ToDto).ToArrayAsync(cancellationToken);

    public Task NoteMessageAsync(AccountScope scope, MessageId message, int unreadable, CancellationToken cancellationToken) => MailboxOf(scope)
        .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastMessageId, message.Value).SetProperty(row => row.Unreadable, row => row.Unreadable + unreadable), cancellationToken);

    public Task NoteRunAsync(AccountScope scope, DateTimeOffset at, CancellationToken cancellationToken) =>
        MailboxOf(scope).ExecuteUpdateAsync(set => set.SetProperty(row => row.LastRunAt, at), cancellationToken);

    public async Task<bool> AddReportAsync(AccountScope scope, DmarcReport report, bool isVerified, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        // A forged one must not keep the true one with the same name out.
        var known = ReportsOf(scope).Where(row => row.Domain == report.Policy.Domain && row.Reporter == report.Reporter && row.ReportKey == report.ReportId);
        if (await known.AnyAsync(row => row.IsVerified || !isVerified, cancellationToken) || !await database.Accounts.AnyAsync(row => row.Id == scope.AccountId.Value && row.PrincipalId == scope.PrincipalId.Value, cancellationToken))
        {
            return false;
        }

        await known.ExecuteDeleteAsync(cancellationToken);
        var id = Guid.CreateVersion7();
        database.DmarcReports.Add(new()
        {
            AccountId = scope.AccountId.Value, Id = id, Domain = report.Policy.Domain, Reporter = report.Reporter, ReportKey = report.ReportId, BeginsAt = report.Begin, EndsAt = report.End,
            Policy = report.Policy.Policy, Percent = report.Policy.Percent, IsTesting = report.Policy.IsTesting, ReceivedAt = receivedAt, IsVerified = isVerified,
            Rows =
            [
                .. report.Records.Select((record, number) => new DmarcRowEntity
                {
                    AccountId = scope.AccountId.Value, ReportId = id, Number = number, Source = record.Source, Count = record.Count, Disposition = record.Disposition, IsDkimAligned = record.IsDkimAligned,
                    IsSpfAligned = record.IsSpfAligned, HeaderFrom = record.HeaderFrom, DkimDomain = record.DkimDomain, DkimSelector = record.DkimSelector, DkimResult = record.DkimResult, SpfDomain = record.SpfDomain,
                    SpfResult = record.SpfResult, OverrideReason = record.Override
                })
            ]
        });
        return true;
    }

    public async Task<IReadOnlyDictionary<string, long>> ListDomainsAsync(AccountScope scope, DateTimeOffset since, CancellationToken cancellationToken) =>
        await ReportsOf(scope).Where(row => row.IsVerified && row.BeginsAt >= since).SelectMany(row => row.Rows, (report, row) => new { report.Domain, row.Count }).GroupBy(row => row.Domain)
            .Select(group => new { Domain = group.Key, Count = group.Sum(row => row.Count) }).ToDictionaryAsync(row => row.Domain, row => row.Count, cancellationToken);

    public async Task<IReadOnlyList<DmarcReportDto>> ListReportsAsync(AccountScope scope, string domain, DateTimeOffset since, CancellationToken cancellationToken) =>
        await ReportsOf(scope).Where(row => row.Domain == domain && row.BeginsAt >= since).OrderByDescending(row => row.EndsAt).ThenBy(row => row.Id)
            .Select(row => new DmarcReportDto(row.Id, row.Reporter, row.BeginsAt, row.EndsAt, new DmarcPolicy(row.Domain, row.Policy, row.Percent, row.IsTesting), row.ReceivedAt, row.IsVerified,
                row.Rows.Sum(entry => entry.Count), row.Rows.Where(entry => !entry.IsDkimAligned && !entry.IsSpfAligned).Sum(entry => entry.Count))).Take(MaxReports).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<DmarcRowDto>> ListRowsAsync(AccountScope scope, string domain, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var rows = await ReportsOf(scope).Where(row => row.IsVerified && row.Domain == domain && row.BeginsAt >= since).SelectMany(row => row.Rows, (report, row) => new { report.BeginsAt, report.EndsAt, Row = row })
            .GroupBy(entry => new
            {
                entry.BeginsAt, entry.EndsAt, entry.Row.Source, entry.Row.Disposition, entry.Row.IsDkimAligned, entry.Row.IsSpfAligned, entry.Row.HeaderFrom, entry.Row.DkimDomain, entry.Row.DkimResult, entry.Row.SpfDomain,
                entry.Row.SpfResult, entry.Row.OverrideReason
            })
            .Select(group => new { group.Key, Count = group.Sum(entry => entry.Row.Count) }).OrderByDescending(row => row.Count).Take(MaxRows).ToArrayAsync(cancellationToken);
        return [.. rows.Select(row => new DmarcRowDto(row.Key.BeginsAt, row.Key.EndsAt, new(row.Key.Source, row.Count, row.Key.Disposition, row.Key.IsDkimAligned, row.Key.IsSpfAligned, row.Key.HeaderFrom,
            row.Key.DkimDomain, DkimSelector: null, row.Key.DkimResult, row.Key.SpfDomain, row.Key.SpfResult, row.Key.OverrideReason)))];
    }

    public Task<int> CountReportsAsync(AccountScope scope, CancellationToken cancellationToken) => ReportsOf(scope).CountAsync(cancellationToken);

    public Task<int> PurgeAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        database.DmarcReports.Unscoped("DMARC reports about days long ago").Where(row => row.EndsAt < before).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<DmarcMailboxEntity> MailboxOf(AccountScope scope) =>
        database.DmarcMailboxes.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<DmarcReportEntity> ReportsOf(AccountScope scope) =>
        database.DmarcReports.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
