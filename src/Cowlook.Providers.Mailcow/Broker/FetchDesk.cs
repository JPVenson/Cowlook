using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// Mail mailcow fetches for one mailbox from somewhere else (architecture/02, section 5.9). People choose among the servers the administrator has
/// released for them, so nobody makes mailcow connect to an address of their own.
/// </summary>
internal sealed class FetchDesk(IMailcowApi api)
{
    /// <summary>mailcow runs the jobs of everybody one after the other.</summary>
    private const int MostJobs = 5;

    public async Task<MailFetchList> ListAsync(string mailbox, CancellationToken cancellationToken) => new(
        [.. (await ListSourcesAsync(mailbox, cancellationToken)).Select(source => new MailSource(source.Id, source.Name, source.Description))],
        [.. (await ListJobsAsync(mailbox, cancellationToken)).Select(job => new MailFetch(job.Id, job.SourceName, job.UserName, StateOf(job), job.IntervalMinutes,
            job.MaxAgeDays == 0 ? null : job.MaxAgeDays, job.Folder.Length == 0 ? null : job.Folder, job.IsActive))]);

    /// <returns>False if the server is not released for the mailbox, the same mail is fetched already, or there are too many.</returns>
    public async Task<bool> AddAsync(string mailbox, MailFetchRequest request, CancellationToken cancellationToken)
    {
        var jobs = await ListJobsAsync(mailbox, cancellationToken);
        if (jobs.Count >= MostJobs || (await ListSourcesAsync(mailbox, cancellationToken)).All(source => source.Id != request.SourceId)
            || jobs.Any(job => job.SourceId == request.SourceId && job.UserName.Equals(request.UserName.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        await api.AddSyncJobAsync(mailbox, request with { UserName = request.UserName.Trim() }, cancellationToken);
        return true;
    }

    /// <returns>False if the mailbox has no such job.</returns>
    public async Task<bool> ChangeAsync(string mailbox, int id, MailFetchPatch patch, CancellationToken cancellationToken)
    {
        if (!await HasAsync(mailbox, id, cancellationToken))
        {
            return false;
        }

        await api.ChangeSyncJobAsync(id, patch, cancellationToken);
        return true;
    }

    /// <returns>False if the mailbox has no such job.</returns>
    public async Task<bool> DeleteAsync(string mailbox, int id, CancellationToken cancellationToken)
    {
        if (!await HasAsync(mailbox, id, cancellationToken))
        {
            return false;
        }

        await api.DeleteSyncJobAsync(id, cancellationToken);
        return true;
    }

    private static string StateOf(MailcowSyncJob job) => job switch
    {
        { IsRunning: true } => "running",
        { HasRun: false } => "waiting",
        { HasSucceeded: true } => "done",
        { ExitStatus: { } status } when status.Contains("AUTHENTICATION", StringComparison.OrdinalIgnoreCase) => "credentials",
        { ExitStatus: { } status } when status.Contains("CONNECTION", StringComparison.OrdinalIgnoreCase) || status.Contains("TLS", StringComparison.OrdinalIgnoreCase) => "unreachable",
        { ExitStatus: { } status } when status.Contains("QUOTA", StringComparison.OrdinalIgnoreCase) => "full",
        _ => "failed"
    };

    private async Task<bool> HasAsync(string mailbox, int id, CancellationToken cancellationToken) => (await ListJobsAsync(mailbox, cancellationToken)).Any(job => job.Id == id);

    private async Task<IReadOnlyList<MailcowSyncJob>> ListJobsAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. (await api.ListSyncJobsAsync(mailbox, cancellationToken)).Where(job => job.Mailbox.Equals(mailbox, StringComparison.OrdinalIgnoreCase))];

    private async Task<IReadOnlyList<MailcowSource>> ListSourcesAsync(string mailbox, CancellationToken cancellationToken)
    {
        var domain = mailbox[(mailbox.LastIndexOf('@') + 1)..];
        return [.. (await api.ListSourcesAsync(cancellationToken)).Where(source => source.TakesPassword && source.Scope switch
        {
            "all" => true,
            "domain" => source.Domains.Contains(domain, StringComparer.OrdinalIgnoreCase),
            _ => source.Users.Contains(mailbox, StringComparer.OrdinalIgnoreCase)
        }).OrderBy(source => source.Name, StringComparer.OrdinalIgnoreCase)];
    }
}
