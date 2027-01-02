using System.Buffers.Binary;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Dmarc;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Dmarc;

/// <remarks>Every person can do this for their own mailbox and sees nothing but what has come there. So it needs no administrator.</remarks>
internal sealed class DmarcService(
    IDmarcRepository reports, IAccountRepository accounts, IMessageRepository messages, IMessageContentService contents, IMessageReader reader, IMessageActionService actions, IUnitOfWork unitOfWork, MailServers servers,
    DmarcRecordCheck records, HostNames hosts, DmarcWorker worker, TimeProvider clock) : IDmarcService
{
    private const int ChunkSize = 50;

    /// <summary>A message has one report. More than a few attachments are something else.</summary>
    private const int MaxAttachments = 5;

    /// <summary>Folders are synchronised side by side, so a message can be stored after one that was seen later. Whoever has looked in between would never find it.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(2);

    public async Task<DmarcOverview> GetAsync(PrincipalScope scope, Guid accountId, string? domain, int days, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var mailbox = await reports.FindMailboxAsync(account.Scope, cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        // Some reports begin in the evening before the day they are about.
        var since = new DateTimeOffset(today.AddDays(-days), TimeOnly.MinValue, TimeSpan.Zero);
        var counts = mailbox is null ? new Dictionary<string, long>() : await reports.ListDomainsAsync(account.Scope, since, cancellationToken);
        string[] domains = [.. counts.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => entry.Key)];
        var shown = DmarcDomains.Normalize(domain) ?? domains.FirstOrDefault() ?? DmarcDomains.Normalize((mailbox?.Address ?? account.Address).Split('@')[^1]) ?? "";
        if (mailbox is null)
        {
            return DmarcAnalysis.Create(null, 0, [], shown, days, [], [], await records.FindAsync(shown, address: null, cancellationToken), new Dictionary<string, string>(), today);
        }

        var rows = await reports.ListRowsAsync(account.Scope, shown, since, cancellationToken);
        var names = hosts.FindAsync(rows.GroupBy(row => row.Record.Source).OrderByDescending(group => group.Sum(row => row.Record.Count)).Select(group => group.Key.ToString()), cancellationToken);
        var record = records.FindAsync(shown, mailbox.Address, cancellationToken);
        return DmarcAnalysis.Create(mailbox, await reports.CountReportsAsync(account.Scope, cancellationToken), domains, shown, days, await reports.ListReportsAsync(account.Scope, shown, since, cancellationToken), rows,
            await record, await names, today);
    }

    public async Task<DmarcOverview> SetUpAsync(PrincipalScope scope, Guid accountId, DmarcSetupRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var address = request.Address.Trim().ToLowerInvariant();
        if (!AddressPattern.IsAddress(address) || DmarcDomains.Normalize(address.Split('@')[^1]) is null)
        {
            throw new RequestRefusedException(ProblemCodes.ValidationFailed, "address: this is no mail address.");
        }

        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await reports.PutMailboxAsync(new(account.Scope, address, request.AfterReading, clock.GetUtcNow()), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        worker.Wake();
        return await GetAsync(scope, accountId, domain: null, days: 30, cancellationToken);
    }

    public async Task EndAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await reports.DeleteMailboxAsync(account.Scope, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> RunAsync(DmarcMailboxDto mailbox, CancellationToken cancellationToken)
    {
        var scope = new PrincipalScope(mailbox.Account.PrincipalId);
        var account = await FindAccountAsync(scope, mailbox.Account.AccountId.Value, cancellationToken);
        var (server, last, added) = (servers.Find(account.BackEndId)?.Hostname ?? "", WhereToBegin(mailbox), 0);
        while (true)
        {
            var (found, end) = await messages.ListAddressedToAsync(mailbox.Account, mailbox.Address, last, ChunkSize, cancellationToken);
            foreach (var message in found)
            {
                added += await ReadAsync(scope, mailbox, message, server, cancellationToken);
            }

            if (end is not { } seen)
            {
                break;
            }

            last = seen;
            if (IsNew(mailbox, seen))
            {
                await reports.NoteMessageAsync(mailbox.Account, seen, unreadable: 0, cancellationToken);
            }
        }

        await reports.NoteRunAsync(mailbox.Account, clock.GetUtcNow(), cancellationToken);
        return added;
    }

    private static bool IsNew(DmarcMailboxDto mailbox, MessageId message) => mailbox.LastMessage is not { } last || message.Value.CompareTo(last.Value) > 0;

    /// <summary>Once more a little before the end of the last time, unless everything from then was stored long before somebody looked.</summary>
    private static MessageId? WhereToBegin(DmarcMailboxDto mailbox)
    {
        if (mailbox.LastMessage is not { } last)
        {
            return null;
        }

        // An id of version 7 begins with its time.
        var id = last.Value.ToByteArray(bigEndian: true);
        var time = BinaryPrimitives.ReadInt64BigEndian(id) >> 16;
        if (mailbox.LastRunAt is { } run && run.ToUnixTimeMilliseconds() - time > Overlap.TotalMilliseconds)
        {
            return last;
        }

        Array.Clear(id);
        BinaryPrimitives.WriteInt64BigEndian(id, (time - (long)Overlap.TotalMilliseconds) << 16);
        return new(new Guid(id, bigEndian: true));
    }

    /// <summary>One message after the other is noted, so that a lost connection begins where it was.</summary>
    private async Task<int> ReadAsync(PrincipalScope scope, DmarcMailboxDto mailbox, MessageDto message, string server, CancellationToken cancellationToken)
    {
        var (found, isVerified) = await OpenAsync(scope, message, server, cancellationToken);
        var added = 0;
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            foreach (var report in found)
            {
                added += await reports.AddReportAsync(mailbox.Account, report, isVerified, message.ReceivedAt, cancellationToken) ? 1 : 0;
            }

            if (IsNew(mailbox, message.Id))
            {
                await reports.NoteMessageAsync(mailbox.Account, message.Id, found.Count == 0 ? 1 : 0, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // Whatever else was sent to the address stays, and so does a forged report, because somebody may want to see it.
        if (found.Count > 0 && isVerified && mailbox.AfterReading is "markRead" or "trash" && !(mailbox.AfterReading == "markRead" && message.IsSeen))
        {
            await actions.ApplyAsync(scope, new(new(MessageIds: [message.Id.Value], SourceFolderId: message.FolderId.Value), mailbox.AfterReading == "trash" ? new("delete") : new("setRead", Value: true)), cancellationToken);
        }

        return added;
    }

    private async Task<(IReadOnlyList<DmarcReport> Reports, bool IsVerified)> OpenAsync(PrincipalScope scope, MessageDto message, string server, CancellationToken cancellationToken)
    {
        try
        {
            await using var raw = (await contents.OpenReadableAsync(scope, message.Id.Value, cancellationToken)).Content;
            var found = new List<DmarcReport>();
            foreach (var attachment in reader.Read(raw).Attachments.Take(MaxAttachments))
            {
                if (reader.OpenPart(raw, attachment.PartId) is { } part)
                {
                    await using (part)
                    {
                        found.AddRange(DmarcReportReader.Read(part) is { } report ? [report] : []);
                    }
                }
            }

            raw.Position = 0;
            return (found, !ListHeaders.IsForged(await RawHeaders.ReadAsync(raw, cancellationToken), server));
        }
        catch (ResourceNotFoundException)
        {
            // Somebody has deleted it meanwhile.
            return ([], true);
        }
    }

    private async Task<AccountDto> FindAccountAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
}
