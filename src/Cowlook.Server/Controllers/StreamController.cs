using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class StreamController(IStateService states, IEventStreamService stream) : ApiControllerBase
{
    [HttpGet(Routes.States)]
    public Task<StateVector> GetStatesAsync(CancellationToken cancellationToken) => states.GetAsync(Scope, cancellationToken);

    /// <summary>Tells the browser what has changed, for as long as it listens (architecture/05, section 6).</summary>
    [HttpGet(Routes.Stream), Produces("text/event-stream")]
    public async Task StreamAsync(CancellationToken cancellationToken)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers["X-Accel-Buffering"] = "no";
        HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
        await stream.WriteAsync(CurrentSession, Response.Body, cancellationToken);
    }
}
