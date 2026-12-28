using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <param name="OccurrenceKey">For a series: the occurrence the other members describe.</param>
/// <param name="Priority">1 is the highest and 9 the lowest, 0 is none.</param>
/// <param name="SearchText">Title and notes, folded for searching.</param>
public sealed record TaskSummaryDto(
    string? OccurrenceKey,
    CalendarTimeDto? Start,
    CalendarTimeDto? Due,
    TaskProgress Progress,
    DateTimeOffset? CompletedAt,
    int Priority,
    bool HasNotes,
    int StepCount,
    int CompletedStepCount,
    DateTimeOffset? CreatedAt,
    string SearchText);
