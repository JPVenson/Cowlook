using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>Tasks and their lists. A list is a calendar that takes tasks, so it is created and changed as one.</summary>
public interface ITaskRepository
{
    /// <param name="today">The day it is here, for the number of My Day.</param>
    Task<TaskListResponse> ListListsAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Which accounts there are, and where a new list is possible.</summary>
    Task<IReadOnlyList<CalendarAccountStatus>> ListAccountsAsync(CancellationToken cancellationToken);

    Task<CalendarSummary> CreateListAsync(CalendarCreateRequest request, CancellationToken cancellationToken);

    Task<CalendarSummary> ChangeListAsync(Guid id, CalendarChangeRequest change, CancellationToken cancellationToken);

    Task DeleteListAsync(Guid id, CancellationToken cancellationToken);

    Task<TaskWindow> QueryAsync(TaskQuery query, CancellationToken cancellationToken);

    Task<TaskDetail> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<TaskDetail> CreateAsync(TaskCreateRequest request, CancellationToken cancellationToken);

    /// <param name="etag">What the person was looking at, or null to change whatever is there.</param>
    Task<TaskDetail> ChangeAsync(Guid id, TaskChangeRequest change, string? etag, CancellationToken cancellationToken);

    Task<TaskDetail> CompleteAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken);

    Task<TaskDetail> ReopenAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken);

    Task ArrangeAsync(TaskArrangeRequest request, CancellationToken cancellationToken);

    Task MoveAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
