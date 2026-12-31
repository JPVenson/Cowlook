using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>The body of the request is a file of any type, not JSON. It may be as large as the installation allows for uploads, unless there is another limit.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class AcceptsFileAttribute : Attribute, IResourceFilter
{
    /// <summary>For files that are never large. 0 stands for the limit of the installation.</summary>
    public long MaxBytes { get; init; }

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var limit = MaxBytes > 0 ? MaxBytes : context.HttpContext.RequestServices.GetRequiredService<HostingOptions>().MaxUploadSize;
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
