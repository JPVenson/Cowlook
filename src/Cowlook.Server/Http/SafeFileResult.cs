using Cowlook.Core.Rendering;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Http;

/// <summary>
/// The one way in which bytes of strangers reach a browser (architecture/10, section 6). The type comes from the bytes, never
/// from the sender, and everything but a picture, and a PDF somebody wants to see, is a download.
/// </summary>
/// <param name="showsPdf">
/// Leaves a PDF to the viewer of the browser, in the same sandbox as everything else. Anything that only calls itself a PDF is saved.
/// </param>
internal sealed class SafeFileResult(Stream content, string? downloadName, TimeSpan? cacheFor = null, string? shownAs = null, bool showsPdf = false) : IActionResult
{
    public async Task ExecuteResultAsync(ActionContext context)
    {
        await using var _ = content;
        var response = context.HttpContext.Response;
        var start = new byte[RasterImage.SignatureLength];
        var length = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, context.HttpContext.RequestAborted);
        var image = RasterImage.Detect(start.AsSpan(0, length));
        var isPdf = showsPdf && start.AsSpan(0, length).StartsWith("%PDF-"u8);
        if (downloadName is null && image is null)
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        response.ContentType = isPdf ? "application/pdf" : shownAs ?? image ?? "application/octet-stream";
        response.Headers.CacheControl = cacheFor is { } duration ? $"private, max-age={(int)duration.TotalSeconds}" : "no-store";
        response.Headers.Pragma = default;
        response.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; sandbox";
        if (downloadName is not null)
        {
            var disposition = new ContentDispositionHeaderValue(shownAs is null && !isPdf ? "attachment" : "inline");
            disposition.SetHttpFileName(downloadName);
            response.Headers.ContentDisposition = disposition.ToString();
        }

        if (content.CanSeek)
        {
            response.ContentLength = content.Length;
        }

        await response.Body.WriteAsync(start.AsMemory(0, length), context.HttpContext.RequestAborted);
        await content.CopyToAsync(response.Body, context.HttpContext.RequestAborted);
    }
}
