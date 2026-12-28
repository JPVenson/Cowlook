using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>From when to when a resource can appear in a calendar at all.</summary>
/// <param name="FirstStart">Null if nothing in the resource has a time.</param>
/// <param name="End">The end of the last occurrence, coarse for floating times and dates. Null if there is no end.</param>
public sealed record SeriesExtent(EventTime? FirstStart, Instant? End);
