using Cowlook.Persistence.Repositories;
using Cowlook.Contracts;
using Cowlook.Server;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Api;

internal sealed class ApiRequestProtectionFilter(ICowlookRepository repository, IConfiguration configuration)
    : IAsyncActionFilter
{
    private readonly string origin = RequestProtection.GetOrigin(configuration);

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        if (context.ActionDescriptor is ControllerActionDescriptor descriptor
            && descriptor.ControllerTypeInfo.IsDefined(typeof(DevelopmentOnlyAttribute), inherit: true)
            && !http.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            context.Result = Problem(context, 404, "not-found");
            return;
        }
        var client = request.Headers["Cowlook-Client"];
        if (client.Count != 1 || string.IsNullOrWhiteSpace(client[0])
            || !RequestProtection.SameOrigin(request, origin, "empty"))
        {
            context.Result = Problem(context, 403, "csrf-rejected");
            return;
        }

        if (request.Cookies[SessionCookie.Name] is not { } secret || repository.FindSession(secret) is not { } session)
        {
            context.Result = Problem(context, 401, "unauthenticated");
            return;
        }

        var principal = request.Headers["Cowlook-Principal"];
        var bootstrap = request.Path.Value?.EndsWith('/' + Routes.Bootstrap, StringComparison.Ordinal) == true;
        if ((!bootstrap || principal.Count > 0)
            && (principal.Count != 1 || principal[0] != session.PrincipalId.ToString("D")))
        {
            context.Result = Problem(context, 409, "principal-changed");
            return;
        }

        if (!HttpMethods.IsGet(request.Method)
            && (request.ContentType is not null || http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            && !request.HasJsonContentType())
        {
            context.Result = Problem(context, 415, "unsupported-media-type");
            return;
        }

        SessionCookie.SetSession(http, session);
        await next();
    }

    private static ObjectResult Problem(ActionExecutingContext context, int status, string code)
    {
        var details = new ProblemDetails
        {
            Status = status,
            Type = $"urn:cowlook:problem:{code}",
            Title = code
        };
        details.Extensions["code"] = code;
        return new ObjectResult(details) { StatusCode = status };
    }
}

[AttributeUsage(AttributeTargets.Class)]
internal sealed class DevelopmentOnlyAttribute : Attribute;
