using System.Net.Http.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpTaskRepository(ApiClient api) : ITaskRepository
{
    public Task<TaskListResponse> ListListsAsync(DateOnly today, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.TaskLists}?today={today:yyyy-MM-dd}", CowlookJsonContext.Default.TaskListResponse, cancellationToken);

    public async Task<IReadOnlyList<CalendarAccountStatus>> ListAccountsAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.Calendars, CowlookJsonContext.Default.CalendarListResponse, cancellationToken)).Accounts;

    public Task<CalendarSummary> CreateListAsync(CalendarCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Calendars, request, CowlookJsonContext.Default.CalendarCreateRequest, CowlookJsonContext.Default.CalendarSummary, cancellationToken);

    public Task<CalendarSummary> ChangeListAsync(Guid id, CalendarChangeRequest change, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Calendars}/{id}", change, CowlookJsonContext.Default.CalendarChangeRequest, CowlookJsonContext.Default.CalendarSummary, cancellationToken);

    public Task DeleteListAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Calendars}/{id}", cancellationToken);

    public Task<TaskWindow> QueryAsync(TaskQuery query, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.TaskWindow, query, CowlookJsonContext.Default.TaskQuery, CowlookJsonContext.Default.TaskWindow, cancellationToken);

    public Task<TaskDetail> GetAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Tasks}/{id}", CowlookJsonContext.Default.TaskDetail, cancellationToken);

    public Task<TaskDetail> CreateAsync(TaskCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Tasks, request, CowlookJsonContext.Default.TaskCreateRequest, CowlookJsonContext.Default.TaskDetail, cancellationToken);

    public Task<TaskDetail> ChangeAsync(Guid id, TaskChangeRequest change, string? etag, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Tasks}/{id}", JsonContent.Create(change, CowlookJsonContext.Default.TaskChangeRequest), CowlookJsonContext.Default.TaskDetail, cancellationToken, etag);

    public Task<TaskDetail> CompleteAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken) => SetCompletedAsync(id, Routes.TaskComplete, occurrenceKey, cancellationToken);

    public Task<TaskDetail> ReopenAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken) => SetCompletedAsync(id, Routes.TaskReopen, occurrenceKey, cancellationToken);

    public Task MoveAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken) =>
        api.PostAsync($"{Routes.Tasks}/{id}/{Routes.TaskMove}", request, CowlookJsonContext.Default.ItemMoveRequest, cancellationToken);

    public Task ArrangeAsync(TaskArrangeRequest request, CancellationToken cancellationToken) =>
        api.PostAsync(Routes.TaskOrder, request, CowlookJsonContext.Default.TaskArrangeRequest, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.Tasks}/{id}", cancellationToken);

    private Task<TaskDetail> SetCompletedAsync(Guid id, string action, string? occurrenceKey, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Tasks}/{id}/{action}", new(occurrenceKey), CowlookJsonContext.Default.TaskCompleteRequest, CowlookJsonContext.Default.TaskDetail, cancellationToken);
}
