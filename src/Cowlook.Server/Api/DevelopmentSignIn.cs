using Cowlook.Persistence.Repositories;
using Microsoft.AspNetCore.Antiforgery;

namespace Cowlook.Server;

public static class DevelopmentSignIn
{
    public static void MapDevelopmentSignIn(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.MapPost("/auth/dev-sign-in", SignInAsync);
        }
    }

    private static async Task<IResult> SignInAsync(HttpContext http, ICowlookRepository repository,
        IConfiguration configuration, IAntiforgery antiforgery, CancellationToken cancellationToken)
    {
        var origin = RequestProtection.GetOrigin(configuration);
        if (!RequestProtection.SameOrigin(http.Request, origin, "document") || !http.Request.HasFormContentType)
        {
            return ApiProblem.Create(403, "csrf-rejected");
        }

        if (!ApiProblem.WithinLimit(http, 8 * 1024))
        {
            return ApiProblem.Create(413, "payload-too-large");
        }

        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            return ApiProblem.Create(403, "csrf-rejected");
        }

        var form = await http.Request.ReadFormAsync(cancellationToken);
        var shared = form["sharedComputer"].ToString() is "true" or "on";
        var created = repository.CreateSession(repository.EnsureDevelopmentPrincipal(), shared);
        var row = created.Row;
        var secret = created.Secret;
        var cookie = SessionCookie.Options(http.Request.IsHttps || origin.StartsWith("https://", StringComparison.Ordinal));
        if (!shared)
        {
            cookie.Expires = row.AbsoluteExpiresAt;
        }

        http.Response.Cookies.Append(SessionCookie.Name, secret, cookie);
        return Results.Redirect("/");
    }
}
