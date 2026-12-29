using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Keeps calendars, tasks and contacts of people who are here up to date, and does their work at the calendar server. No server
/// reports changes, so it asks once a minute (D-25).
/// </summary>
internal interface IGroupwareEngine
{
    /// <summary>
    /// Runs a write. Writes of one account come one after the other, a synchronisation may run beside them. Whoever stops waiting does
    /// not stop the work, because its result has to get into the store.
    /// </summary>
    /// <param name="work">Gets the server and the services of a scope that sees this account only.</param>
    /// <exception cref="ProviderException">The server failed or refused.</exception>
    Task<T> RunAsync<T>(AccountScope scope, Func<IGroupwareProviders, IServiceProvider, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>Compares everything with the server now.</summary>
    /// <exception cref="ProviderException">The server failed.</exception>
    Task SynchronizeAsync(AccountScope scope, CancellationToken cancellationToken);

    GroupwareActivity GetActivity(AccountId accountId);

    /// <summary>Compares the calendars of somebody who is not here once.</summary>
    void Visit(PrincipalScope scope);

    /// <summary>Somebody who is here has got another account, or a new password for one.</summary>
    void NoteAccount(PrincipalScope scope);
}
