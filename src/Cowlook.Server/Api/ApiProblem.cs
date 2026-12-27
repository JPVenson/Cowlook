using Microsoft.AspNetCore.Http.Features;

namespace Cowlook.Server;

internal static class ApiProblem
{
    internal static IResult Create(int status, string code, object? errors = null, string? currentEtag = null)
    {
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code };
        if (errors is not null)
        {
            extensions.Add("errors", errors);
        }
        if (currentEtag is not null)
        {
            extensions.Add("currentEtag", currentEtag);
        }
        return Results.Problem(type: $"urn:cowlook:problem:{code}", statusCode: status, extensions: extensions);
    }

    internal static bool WithinLimit(HttpContext http, int bytes)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = bytes;
        }

        return http.Request.ContentLength is null || http.Request.ContentLength <= bytes;
    }
}
