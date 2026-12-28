using Cowlook.Core.Repositories;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.calendar_item: what is shown of an event, a task, or an occurrence that differs from its series.</summary>
internal sealed class CalendarItemEntity
{
    public required Guid AccountId { get; init; }
    public required Guid ObjectId { get; init; }

    /// <summary>Empty for a single item or a series.</summary>
    public required string ItemKey { get; init; }
    public required ItemSummaryDto Summary { get; init; }
    public AccountEntity? Account { get; init; }
    public CalendarObjectEntity? Object { get; init; }
}
