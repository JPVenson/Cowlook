using Cowlook.Contracts;
using Cowlook.Server.Configuration;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>Protects a sign-in form, which cannot send the headers of the API.</summary>
internal sealed class SignInFormFilter(IAntiforgery antiforgery, HostingOptions hosting) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        if (!RequestOrigin.IsSameOrigin(request, hosting, destination: "document") || !request.HasFormContentType
            || !await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            context.Result = ApiProblems.Create(context.HttpContext, ProblemCodes.CsrfRejected).ToResult();
        }
    }
}
