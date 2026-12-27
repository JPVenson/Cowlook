using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Server.Api;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class CowlookController(
    ICowlookApplicationService service) : ControllerBase
{
    [HttpGet(Routes.Bootstrap)]
    public ActionResult<BootstrapResponse> Bootstrap()
    {
        var scope = SessionCookie.GetScope(HttpContext);
        return Ok(service.GetBootstrap(scope, SessionCookie.GetSession(HttpContext)));
    }

    [HttpGet(Routes.Session)]
    public ActionResult<SessionResponse> Session()
    {
        var scope = SessionCookie.GetScope(HttpContext);
        return Ok(service.GetSession(scope, SessionCookie.GetSession(HttpContext)));
    }

    [HttpGet(Routes.Accounts)]
    public ActionResult<object> Accounts() => Ok(new { items = service.GetAccounts(SessionCookie.GetScope(HttpContext)) });

    [HttpGet(Routes.Folders)]
    public ActionResult<object> Folders([FromQuery(Name = "accountId")] string[] accountIds)
    {
        var ids = new List<Guid>();
        foreach (var raw in accountIds)
        {
            if (!Guid.TryParseExact(raw, "D", out var id))
                return ProblemResult(404, "not-found");
            ids.Add(id);
        }

        try
        {
            return Ok(new { items = service.GetFolders(SessionCookie.GetScope(HttpContext), ids) });
        }
        catch (KeyNotFoundException)
        {
            return ProblemResult(404, "not-found");
        }
    }

    [HttpPost(Routes.SignOut)]
    public ActionResult<object> SignOutSession()
    {
        service.EndSession(SessionCookie.GetSession(HttpContext));
        return SignedOut();
    }

    [HttpPost(Routes.EndAllSessions)]
    public ActionResult<object> EndAllSessions()
    {
        service.EndAllSessions(SessionCookie.GetScope(HttpContext));
        return SignedOut();
    }

    private ActionResult<object> SignedOut()
    {
        HttpContext.Response.Cookies.Delete(SessionCookie.Name, SessionCookie.Options(HttpContext.Request.IsHttps));
        HttpContext.Response.Headers["Clear-Site-Data"] = "\"cache\", \"storage\"";
        return Ok(new { nextUrl = "/" + Routes.Login });
    }

    private ObjectResult ProblemResult(int status, string code)
    {
        var details = new ProblemDetails { Status = status, Type = $"urn:cowlook:problem:{code}", Title = code };
        details.Extensions["code"] = code;
        return StatusCode(status, details);
    }
}
