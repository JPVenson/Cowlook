using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A series is being divided. It takes two writes, and the server can stop between them.</summary>
/// <param name="Id">The series that ends before the occurrence.</param>
/// <param name="OccurrenceKey">Where the new series begins.</param>
/// <param name="Following">Id of the new series, and its UID as well.</param>
public sealed record SplitNote(CalendarItemId Id, string OccurrenceKey, Guid Following);
