using Cowlook.Server.Http;
using Cowlook.Server.Services.Keys;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>
/// The keys people have published, where the mail programs of others look for them (OpenPGP Web Key Directory). The address in the question is a
/// hash, and an address without a key looks like one that does not exist.
/// </summary>
[EnableRateLimiting(RateLimits.Published), Route(".well-known/openpgpkey/{domain}")]
public sealed class KeyDirectoryController(IPublishedKeys keys) : ControllerBase
{
    [HttpGet("hu/{hash}")]
    public async Task<IActionResult> GetAsync(string domain, string hash, CancellationToken cancellationToken)
    {
        if (await keys.FindAsync(domain, hash, cancellationToken) is not { } key)
        {
            return NotFound();
        }

        // Pages of others may ask as well, for example web mail that encrypts in the browser.
        Response.Headers.AccessControlAllowOrigin = "*";
        Response.Headers.CacheControl = "public, max-age=600";
        Response.Headers.Pragma = default;
        return File(key, "application/octet-stream");
    }

    /// <summary>Programs ask for this file to find out whether there is a directory. It may be empty.</summary>
    [HttpGet("policy")]
    public IActionResult GetPolicy(string domain) => keys.IsOpen && domain.Length != 0 ? Content("", "text/plain") : NotFound();
}
