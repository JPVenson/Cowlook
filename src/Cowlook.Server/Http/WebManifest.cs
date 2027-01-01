using System.Globalization;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Http;

/// <summary>
/// Lets a browser install cowlook like an application, with an icon and a window of its own. On an iPhone notices need that. Nothing works
/// without the server because of it.
/// </summary>
internal static class WebManifest
{
    public const string Path = "manifest.webmanifest";
    private const string Color = "#1262b0";

    /// <summary>The colour of the header, which the browser gives to the frame of the window.</summary>
    public static string ColorOf(UiOptions ui) => ui.Brand?.Color ?? Color;

    public static IResult Create(UiOptions ui)
    {
        var isGerman = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        return Results.Json(new
        {
            id = "/",
            name = ui.ProductName,
            short_name = ui.ProductName,
            lang = isGerman ? "de" : "en",
            start_url = "/mail",
            scope = "/",
            display = "standalone",
            background_color = "#ffffff",
            theme_color = ColorOf(ui),
            icons = new object[]
            {
                new { src = "/icon-192.png", sizes = "192x192", type = "image/png" },
                new { src = "/icon-512.png", sizes = "512x512", type = "image/png" },
                new { src = "/icon-maskable-512.png", sizes = "512x512", type = "image/png", purpose = "maskable" }
            },
            shortcuts = new object[]
            {
                new { name = isGerman ? "Neue E-Mail" : "New mail", url = "/mail/compose/new" },
                new { name = isGerman ? "Kalender" : "Calendar", url = "/calendar" },
                new { name = isGerman ? "Aufgaben" : "To do", url = "/tasks" }
            },
            share_target = new { action = "/mail/compose/new", method = "GET", @params = new { title = "title", text = "text", url = "url" } },
            protocol_handlers = new object[] { new { protocol = "mailto", url = "/mail/compose/new?link=%s" } }
        }, contentType: "application/manifest+json");
    }
}
