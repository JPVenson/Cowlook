namespace Cowlook.Server;

using Cowlook.Contracts;

/// <summary>
/// Registers shared API middleware and the fallback for unknown API routes.
/// Individual routes are implemented by MVC controllers under <c>Controllers</c>.
/// </summary>
public static class CowlookApi
{
    private static readonly string BuildId = typeof(CowlookApi).Assembly.GetName().Version?.ToString() ?? "dev";

    public static RouteGroupBuilder MapCowlookApi(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            if (http.Request.Path.StartsWithSegments("/api"))
            {
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers["Cowlook-Build"] = BuildId;
            }

            await next(http);
        });

        var api = app.MapGroup("/" + Routes.ApiPrefix).AddEndpointFilter<RequestProtection>();
        app.Map("/api/{**path}", () => ApiProblem.Create(404, "not-found"));
        return api;
    }
}
