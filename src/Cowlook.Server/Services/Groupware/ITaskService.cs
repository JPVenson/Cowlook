using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Tasks of all lists of a person. A list is a calendar that takes tasks.</summary>
/// <exception cref="ResourceNotFoundException">The task or the list does not exist or belongs to somebody else.</exception>
public interface ITaskService
{
    Task<TaskListResponse> ListListsAsync(PrincipalScope scope, DateOnly today, CancellationToken cancellationToken);

    Task<TaskWindow> QueryAsync(PrincipalScope scope, TaskQuery query, CancellationToken cancellationToken);

    Task<TaskDetail> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<TaskDetail> CreateAsync(PrincipalScope scope, TaskCreateRequest request, CancellationToken cancellationToken);

    /// <param name="ifMatch">The version the change was built on, or null.</param>
    Task<TaskDetail> ChangeAsync(PrincipalScope scope, Guid id, TaskChangeRequest request, string? ifMatch, CancellationToken cancellationToken);

    /// <param name="occurrenceKey">One occurrence of a task that repeats. Null means the task or the whole series.</param>
    Task<TaskDetail> SetCompletedAsync(PrincipalScope scope, Guid id, string? occurrenceKey, bool isCompleted, CancellationToken cancellationToken);

    /// <summary>Sets the places of tasks in the order by hand. The calendar server does not hear of it.</summary>
    /// <exception cref="ResourceNotFoundException">There is none of these tasks any more.</exception>
    Task ArrangeAsync(PrincipalScope scope, IReadOnlyList<TaskPlacement> places, CancellationToken cancellationToken);

    Task MoveAsync(PrincipalScope scope, Guid id, ItemMoveRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, Guid id, string? ifMatch, CancellationToken cancellationToken);
}
