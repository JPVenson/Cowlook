using NodaTime;

namespace Cowlook.Core.Calendar;

/// <param name="Now">Written as the time of the change.</param>
/// <param name="UserAddresses">
/// Every address the calendar server recognises as the user. The user organises a meeting if its organiser is among them.
/// </param>
public sealed record EditContext(Instant Now, IReadOnlyCollection<string> UserAddresses);
