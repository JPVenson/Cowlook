using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The rooms and things that can be booked for a meeting of the own mailbox.</summary>
public interface IRoomService
{
    /// <summary>Empty until they were read, and where there are none.</summary>
    IReadOnlyList<BookableRoom> Items { get; }

    /// <summary>Asks once in a session. Whoever cannot be told about rooms sees none, which hinders nobody.</summary>
    Task LoadAsync();
}
