using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>The body of the request is a file of any type, not JSON. It may be as large as the installation allows for uploads.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class AcceptsFileAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var limit = context.HttpContext.RequestServices.GetRequiredService<HostingOptions>().MaxUploadSize;
        if (context.HttpContext.Request.ContentLength > limit)
        {
            context.Result = ApiProblems.Create(context.HttpContext, ProblemCodes.PayloadTooLarge).ToResult();
        }
        else if (context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            // Without a length in the header the limit applies while reading.
            feature.MaxRequestBodySize = limit;
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
