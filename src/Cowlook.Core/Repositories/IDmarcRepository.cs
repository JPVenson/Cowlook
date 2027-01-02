using Cowlook.Core.Dmarc;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>DMARC reports that came to somebody, and where the server looks for more.</summary>
public interface IDmarcRepository
{
    Task<DmarcMailboxDto?> FindMailboxAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Starts or changes the search. With another address it begins anew, and the reports stay.</summary>
    Task PutMailboxAsync(DmarcMailboxDto mailbox, CancellationToken cancellationToken);

    /// <summary>Ends the search and deletes all reports of the mailbox.</summary>
    Task DeleteMailboxAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>For everybody. For the worker only.</summary>
    Task<IReadOnlyList<DmarcMailboxDto>> ListMailboxesAsync(CancellationToken cancellationToken);

    /// <param name="unreadable">How many more messages had no report.</param>
    Task NoteMessageAsync(AccountScope scope, MessageId message, int unreadable, CancellationToken cancellationToken);

    Task NoteRunAsync(AccountScope scope, DateTimeOffset at, CancellationToken cancellationToken);

    /// <returns>False if it is known. Reporters send the same one again if they are not sure that it has arrived.</returns>
    Task<bool> AddReportAsync(AccountScope scope, DmarcReport report, bool isVerified, DateTimeOffset receivedAt, CancellationToken cancellationToken);

    /// <summary>How many messages the verified reports since then name, for each domain.</summary>
    Task<IReadOnlyDictionary<string, long>> ListDomainsAsync(AccountScope scope, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>The latest first.</summary>
    Task<IReadOnlyList<DmarcReportDto>> ListReportsAsync(AccountScope scope, string domain, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>The rows of all verified reports. Equal ones of the same time are put together.</summary>
    Task<IReadOnlyList<DmarcRowDto>> ListRowsAsync(AccountScope scope, string domain, DateTimeOffset since, CancellationToken cancellationToken);

    Task<int> CountReportsAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Deletes reports about days before the time given, of everybody. For the worker only.</summary>
    Task<int> PurgeAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
