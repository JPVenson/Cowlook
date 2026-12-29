using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Groupware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class EventsController(IEventService events) : ApiControllerBase
{
    [HttpPost(Routes.EventWindow), RequestSizeLimit(16 * 1024), TakesBody, Problems(ProblemCodes.NotFound)]
    public Task<EventWindow> QueryAsync([FromBody] EventQuery query, CancellationToken cancellationToken) => events.QueryAsync(Scope, query, cancellationToken);

    [HttpPost(Routes.EventSearch), RequestSizeLimit(16 * 1024), TakesBody]
    public Task<EventSearchResult> SearchAsync([FromBody] EventSearch search, CancellationToken cancellationToken) => events.SearchAsync(Scope, search, cancellationToken);

    /// <param name="zone">IANA id of the display zone.</param>
    /// <param name="occurrenceKey">Leave it out for a single event or the whole series.</param>
    [HttpGet(Routes.Events + "/{eventId:guid}"), Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound)]
    public Task<EventDetail> GetAsync(Guid eventId, [FromQuery, Required] string zone, [FromQuery] string? occurrenceKey, CancellationToken cancellationToken) =>
        events.GetAsync(Scope, eventId, occurrenceKey, zone, cancellationToken);

    [HttpPost(Routes.Events), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<EventChangeResponse> CreateAsync([FromBody] EventCreateRequest request, CancellationToken cancellationToken) =>
        events.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch(Routes.Events + "/{eventId:guid}"), RequestSizeLimit(256 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, AcceptsIfMatch]
    [Problems(ProblemCodes.ExceptionsAffected, ProblemCodes.RecurrenceUnsupported, ProblemCodes.StateMismatch)]
    public Task<EventChangeResponse> ChangeAsync(Guid eventId, [FromBody] EventChangeRequest request, CancellationToken cancellationToken) =>
        events.ChangeAsync(Scope, eventId, request, IfMatch.Read(Request), cancellationToken);

    /// <param name="scope"><c>all</c>, <c>this</c> or <c>following</c>, as with a change.</param>
    /// <param name="occurrenceKey">Needed for <c>this</c> and <c>following</c>.</param>
    [HttpDelete(Routes.Events + "/{eventId:guid}"), EnableRateLimiting(RateLimits.Write), GroupwareProblems, AcceptsIfMatch]
    [Problems(ProblemCodes.RecurrenceUnsupported, ProblemCodes.StateMismatch)]
    public async Task<IActionResult> DeleteAsync(Guid eventId, [FromQuery] string? scope, [FromQuery] string? occurrenceKey, CancellationToken cancellationToken)
    {
        await events.DeleteAsync(Scope, eventId, scope ?? "all", occurrenceKey, IfMatch.Read(Request), cancellationToken);
        return NoContent();
    }

    [HttpPost(Routes.Events + "/{eventId:guid}/" + Routes.EventMove), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody, Problems(ProblemCodes.StateMismatch)]
    public async Task<IActionResult> MoveAsync(Guid eventId, [FromBody] ItemMoveRequest request, CancellationToken cancellationToken)
    {
        await events.MoveAsync(Scope, eventId, request, cancellationToken);
        return NoContent();
    }

    [HttpPost(Routes.Events + "/{eventId:guid}/" + Routes.EventRespond), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<EventChangeResponse> AnswerAsync(Guid eventId, [FromBody] EventAnswerRequest request, CancellationToken cancellationToken) =>
        events.AnswerAsync(Scope, eventId, request, cancellationToken);
}
