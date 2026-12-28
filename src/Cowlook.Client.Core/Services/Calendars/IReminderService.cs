using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Tells when an event or a task is due, for as long as cowlook is open (specs/ui-05, section 12).</summary>
public interface IReminderService
{
    /// <summary>Raised when <see cref="Due"/> has changed, and every minute while something is due.</summary>
    event Action? Changed;

    /// <summary>Raised when something new has become due.</summary>
    event Action? Arrived;

    /// <summary>What is due right now, the earliest first.</summary>
    IReadOnlyList<DueReminder> Due { get; }

    bool HasError { get; }

    Task LoadAsync();

    Task SnoozeAsync(IReadOnlyList<string> ids, int minutes);

    Task DismissAsync(IReadOnlyList<string> ids);
}
