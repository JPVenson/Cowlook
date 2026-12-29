using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class TasksController(ITaskService tasks) : ApiControllerBase
{
    /// <summary>The lists with their open tasks. They are created and changed as calendars.</summary>
    /// <param name="today">The day it is for the person, for the number of My Day.</param>
    [HttpGet(Routes.TaskLists), Problems(ProblemCodes.ValidationFailed)]
    public Task<TaskListResponse> ListAsync([FromQuery, Required] DateOnly today, CancellationToken cancellationToken) => tasks.ListListsAsync(Scope, today, cancellationToken);

    [HttpPost(Routes.TaskWindow), RequestSizeLimit(16 * 1024), TakesBody, Problems(ProblemCodes.NotFound)]
    public Task<TaskWindow> QueryAsync([FromBody] TaskQuery query, CancellationToken cancellationToken) => tasks.QueryAsync(Scope, query, cancellationToken);

    [HttpGet(Routes.Tasks + "/{taskId:guid}"), Problems(ProblemCodes.NotFound)]
    public Task<TaskDetail> GetAsync(Guid taskId, CancellationToken cancellationToken) => tasks.GetAsync(Scope, taskId, cancellationToken);

    [HttpPost(Routes.Tasks), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<TaskDetail> CreateAsync([FromBody] TaskCreateRequest request, CancellationToken cancellationToken) => tasks.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.Tasks + "/{taskId:guid}"), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, AcceptsIfMatch]
    [Problems(ProblemCodes.ExceptionsAffected, ProblemCodes.RecurrenceUnsupported, ProblemCodes.StateMismatch)]
    public Task<TaskDetail> ChangeAsync(Guid taskId, [FromBody] TaskChangeRequest request, CancellationToken cancellationToken) =>
        tasks.ChangeAsync(Scope, taskId, request, IfMatch.Read(Request), cancellationToken);

    [HttpPost(Routes.Tasks + "/{taskId:guid}/" + Routes.TaskComplete), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<TaskDetail> CompleteAsync(Guid taskId, [FromBody] TaskCompleteRequest request, CancellationToken cancellationToken) =>
        tasks.SetCompletedAsync(Scope, taskId, request.OccurrenceKey, isCompleted: true, cancellationToken);

    [HttpPost(Routes.Tasks + "/{taskId:guid}/" + Routes.TaskReopen), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<TaskDetail> ReopenAsync(Guid taskId, [FromBody] TaskCompleteRequest request, CancellationToken cancellationToken) =>
        tasks.SetCompletedAsync(Scope, taskId, request.OccurrenceKey, isCompleted: false, cancellationToken);

    [HttpPost(Routes.TaskOrder), RequestSizeLimit(128 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> ArrangeAsync([FromBody] TaskArrangeRequest request, CancellationToken cancellationToken)
    {
        await tasks.ArrangeAsync(Scope, request.Tasks, cancellationToken);
        return NoContent();
    }

    [HttpPost(Routes.Tasks + "/{taskId:guid}/" + Routes.TaskMove), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, Problems(ProblemCodes.StateMismatch)]
    public async Task<IActionResult> MoveAsync(Guid taskId, [FromBody] ItemMoveRequest request, CancellationToken cancellationToken)
    {
        await tasks.MoveAsync(Scope, taskId, request, cancellationToken);
        return NoContent();
    }

    [HttpDelete(Routes.Tasks + "/{taskId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems, AcceptsIfMatch, Problems(ProblemCodes.StateMismatch)]
    public async Task<IActionResult> DeleteAsync(Guid taskId, CancellationToken cancellationToken)
    {
        await tasks.DeleteAsync(Scope, taskId, IfMatch.Read(Request), cancellationToken);
        return NoContent();
    }
}
