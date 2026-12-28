using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="OccurrenceKey">
/// The occurrence of a task that repeats. The next one then takes its place. Null means the single task, or the whole series.
/// </param>
public sealed record TaskCompleteRequest([StringLength(20)] string? OccurrenceKey = null);
