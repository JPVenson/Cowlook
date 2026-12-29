using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// The to-do list: lists, the tasks of the open view, and the task somebody looks at. Everything already shows changes that are
/// still on their way to the server. If one fails, it disappears again and <see cref="Problem"/> says why.
/// </summary>
public interface ITaskService
{
    event Action? Changed;

    /// <summary>The day it is here.</summary>
    DateOnly Today { get; }

    TimeZoneInfo Zone { get; }
    TaskPlace Place { get; }

    /// <summary>Words that are searched in all lists. Empty if the view is shown.</summary>
    string Search { get; }
    TaskSort Sort { get; }

    /// <summary>Whether tasks can be arranged by hand here.</summary>
    bool CanArrange { get; }

    IReadOnlyList<TaskListSummary> Lists { get; }

    /// <summary>The list of the open place, or null for a view over all lists.</summary>
    TaskListSummary? List { get; }

    /// <summary>Where a new task goes, or null if no list can be written.</summary>
    TaskListSummary? TargetList { get; }
    bool CanCreateLists { get; }

    /// <summary>The account whose colleagues share lists, or null.</summary>
    Guid? SharingAccount { get; }

    IReadOnlyList<TaskSummary> Open { get; }
    IReadOnlyList<TaskSummary> Completed { get; }
    int CompletedTotal { get; }

    /// <summary>Not everything has been read. <see cref="ReadMoreAsync"/> goes on.</summary>
    bool HasMore { get; }

    /// <summary>The same for open tasks, which come first.</summary>
    bool HasMoreOpen { get; }

    /// <summary>Offers for My Day. Empty in every other view.</summary>
    IReadOnlyList<TaskSuggestion> Suggestions { get; }

    /// <summary>False until the first answer for this place.</summary>
    bool IsLoaded { get; }

    /// <summary>False while a list is read from the calendar server for the first time.</summary>
    bool IsComplete { get; }
    bool HasReadError { get; }

    /// <summary>Why the last change was not stored: a constant of <see cref="ProblemCodes"/>, or <c>offline</c>. Null if it was.</summary>
    string? Problem { get; }

    /// <summary>The problem concerns a task that could not be opened, not a change.</summary>
    bool IsOpenProblem { get; }

    /// <summary>The row somebody has opened. For a task that repeats it can be an occurrence that is done.</summary>
    TaskDetail? Selected { get; }

    /// <summary>False while only what the row knows is there.</summary>
    bool IsSelectedLoaded { get; }

    TaskConflict? Conflict { get; }

    /// <summary>Open tasks of a place.</summary>
    int CountOf(TaskPlace place);

    /// <summary>Begins to follow changes. Call it when the page appears.</summary>
    Task OpenAsync();

    /// <summary>The page is gone. Changes on their way still arrive.</summary>
    void Leave();

    Task ShowAsync(TaskPlace place);

    Task SearchAsync(string text);

    Task SortAsync(TaskSort sort);

    Task ReadMoreAsync();

    Task RefreshAsync();

    void ForgetProblem();

    Task SelectAsync(TaskSummary task);

    /// <summary>Opens the list of a task and its details, for example from a reminder.</summary>
    /// <returns>False if that is not possible. <see cref="Problem"/> says why.</returns>
    Task<bool> ShowTaskAsync(Guid taskId);

    void CloseSelected();

    /// <returns>Whether it is stored. If not, the text belongs back into the line.</returns>
    Task<bool> AddAsync(NewTask task);

    /// <summary>Changes a task from its row. It applies to whatever is stored.</summary>
    Task<bool> ChangeAsync(TaskSummary task, TaskChangeRequest change);

    /// <summary>Changes the task somebody looks at. If the same was changed elsewhere, <see cref="Conflict"/> asks.</summary>
    /// <param name="seen">
    /// The task as it was when somebody began to type. A newer version may have come to the screen meanwhile, and what is typed
    /// was not meant for that one. Null for a change that is made with one click.
    /// </param>
    Task<bool> EditAsync(TaskChangeRequest change, TaskDetail? seen = null);

    /// <summary>Ends a conflict: the change is made all the same, or forgotten.</summary>
    Task ResolveConflictAsync(bool keepsMine);

    Task SetCompletedAsync(TaskSummary task, bool isCompleted);

    /// <param name="index">The place among the open tasks once the task is taken out.</param>
    Task ArrangeAsync(TaskSummary task, int index);

    Task MoveAsync(TaskSummary task, Guid listId);

    /// <summary>Deletes a task, or the whole series if it repeats.</summary>
    Task DeleteAsync(TaskSummary task);

    /// <summary>Creates a list and opens it.</summary>
    /// <param name="accountId">Null for the own account.</param>
    Task CreateListAsync(string name, string? color, Guid? accountId = null);

    Task ChangeListAsync(Guid listId, CalendarChangeRequest change);

    Task DeleteListAsync(Guid listId);
}
