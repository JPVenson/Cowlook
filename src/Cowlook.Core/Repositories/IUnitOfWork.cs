namespace Cowlook.Core.Repositories;

/// <summary>Lets a service decide which repository calls succeed or fail together.</summary>
public interface IUnitOfWork
{
    /// <summary>Starts a transaction. Disposing it without a commit discards everything done since.</summary>
    Task<IUnitOfWorkTransaction> BeginAsync(CancellationToken cancellationToken);
}
