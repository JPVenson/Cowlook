using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Http;

/// <summary>
/// A download that is made while it is sent, for what would be too large to lie anywhere in between. If it fails half-way, the connection is
/// cut, so that the browser says so and nobody takes the half for the whole.
/// </summary>
internal sealed partial class ArchiveResult(string name, Func<Stream, CancellationToken, Task> write) : IActionResult
{
    public async Task ExecuteResultAsync(ActionContext context)
    {
        var (http, response) = (context.HttpContext, context.HttpContext.Response);
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(name);
        response.ContentType = "application/octet-stream";
        response.Headers.ContentDisposition = disposition.ToString();
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; sandbox";

        // A proxy that collects the answer first would hold back everything and then give up waiting.
        response.Headers["X-Accel-Buffering"] = "no";
        try
        {
            await write(response.Body, http.RequestAborted);
        }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
        {
            // Somebody has closed the page or stopped the download.
        }
        catch (Exception exception) when (response.HasStarted)
        {
            LogBroken(http.RequestServices.GetRequiredService<ILogger<ArchiveResult>>(), exception.Message);
            http.Abort();
        }
    }

    [LoggerMessage(795, LogLevel.Warning, "A download broke off: {Reason}")]
    private static partial void LogBroken(ILogger logger, string reason);
}
