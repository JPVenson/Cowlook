using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Which reminders of events and tasks are due (architecture/09, section 11). No calendar server tells a browser, and none stores that
/// one was put off.
/// </summary>
public interface IReminderService
{
    /// <param name="ahead">How far to look into the future.</param>
    Task<ReminderListResponse> ListAsync(PrincipalScope scope, string zone, TimeSpan ahead, CancellationToken cancellationToken);

    /// <summary>Puts reminders off. One that is unknown by now is left out.</summary>
    Task SnoozeAsync(PrincipalScope scope, IReadOnlyList<string> ids, TimeSpan duration, CancellationToken cancellationToken);

    /// <inheritdoc cref="SnoozeAsync"/>
    Task DismissAsync(PrincipalScope scope, IReadOnlyList<string> ids, CancellationToken cancellationToken);
}
