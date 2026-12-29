namespace Cowlook.Client.Core.Services;

/// <summary>How full the mailboxes are, for the line below their folders.</summary>
public interface IQuotaService
{
    event Action? Changed;

    /// <summary>Asks the first time, and again after a while in which mail has changed.</summary>
    /// <returns>Null until it is known, and for a mailbox without a limit.</returns>
    (long Used, long Limit)? Find(Guid accountId);
}
