using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Notices;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Notices for this browser while no tab of cowlook is open. They end with the session.</summary>
[Route(Routes.ApiPrefix)]
public sealed class NoticesController(INoticeService notices) : ApiControllerBase
{
    [HttpGet(Routes.Notices)]
    public Task<NoticeTargetResponse> GetAsync(CancellationToken cancellationToken) => notices.GetAsync(CurrentSession, cancellationToken);

    /// <summary>Notes this browser, or notes it anew.</summary>
    [HttpPut(Routes.Notices), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public Task<NoticeTargetResponse> SetAsync([FromBody] NoticeTargetRequest request, CancellationToken cancellationToken) => notices.SetAsync(CurrentSession, request, cancellationToken);

    [HttpDelete(Routes.Notices), EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> RemoveAsync(CancellationToken cancellationToken)
    {
        await notices.RemoveAsync(CurrentSession, cancellationToken);
        return NoContent();
    }

    /// <summary>Sends an example to this browser.</summary>
    [HttpPost(Routes.NoticesTest), EnableRateLimiting(RateLimits.Write)]
    public async Task<NoticeTestResponse> TryAsync(CancellationToken cancellationToken) => new(await notices.TryAsync(CurrentSession, cancellationToken));
}
