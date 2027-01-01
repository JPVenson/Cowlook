using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Branding;
using Cowlook.Core.Configuration;
using Cowlook.Server.Configuration;

namespace Cowlook.Server.Http;

/// <summary>
/// The colour and the logo of an organisation. Both are files at an address of their own, so the content policy of the pages stays as strict as
/// without them. They are read when the server starts.
/// </summary>
internal sealed class BrandAssets
{
    private const string StylePath = "/branding/colours.css", LogoPath = "/branding/logo", DarkLogoPath = "/branding/logo-dark";

    /// <summary>For somebody who opens the picture by its address: no script runs, and nothing is loaded.</summary>
    private const string PicturePolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'none'; sandbox";

    private readonly byte[]? _style;
    private readonly BrandLogo? _logo;
    private readonly BrandLogo? _darkLogo;

    public BrandAssets(UiOptions ui)
    {
        if (ui.Brand is { } brand)
        {
            _style = Encoding.UTF8.GetBytes(CreateStyle(brand));
            StyleUrl = $"{StylePath}?v={BrandLogo.VersionOf(_style)}";
        }

        if (ui.BrandingDirectory is { } directory)
        {
            _logo = BrandLogo.Read(directory, BrandLogo.Name).Logo;
            _darkLogo = _logo is null ? null : BrandLogo.Read(directory, BrandLogo.DarkName).Logo;
            LogoUrl = _logo is null ? null : $"{LogoPath}?v={_logo.Version}";
            DarkLogoUrl = _darkLogo is null ? null : $"{DarkLogoPath}?v={_darkLogo.Version}";
        }
    }

    public string? StyleUrl { get; }
    public string? LogoUrl { get; }
    public string? DarkLogoUrl { get; }

    /// <summary>Only what exists gets an address.</summary>
    public void Map(IEndpointRouteBuilder endpoints)
    {
        if (_style is not null)
        {
            endpoints.MapGet(StylePath, (HttpContext context) => Send(context, _style, "text/css; charset=utf-8", StyleUrl));
        }

        if (_logo is not null)
        {
            endpoints.MapGet(LogoPath, (HttpContext context) => Send(context, _logo.Content, _logo.ContentType, LogoUrl, PicturePolicy));
        }

        if (_darkLogo is not null)
        {
            endpoints.MapGet(DarkLogoPath, (HttpContext context) => Send(context, _darkLogo.Content, _darkLogo.ContentType, DarkLogoUrl, PicturePolicy));
        }
    }

    /// <summary>The other headers are the strict ones every answer gets (<see cref="ResponseHeadersMiddleware"/>).</summary>
    private static IResult Send(HttpContext context, byte[] content, string type, string? address, string? policy = null)
    {
        var headers = context.Response.Headers;
        if (context.Request.Path + context.Request.QueryString == address)
        {
            headers.CacheControl = "public, max-age=31536000, immutable";
            headers.Remove("Pragma");
        }

        if (policy is not null)
        {
            headers.ContentSecurityPolicy = policy;
        }

        return Results.Bytes(content, type);
    }

    /// <summary>The first rule is for the pages outside of the application (<c>login.css</c>), the others are for <c>app.css</c>.</summary>
    private static string CreateStyle(BrandPalette brand)
    {
        var (light, dark) = (brand.Light, brand.Dark);
        const string accent = $"""[data-cl-accent="{UiInfo.OrganisationAccent}"]""";
        return $$"""
            :root {
                --cl-primary: {{Both(light.Fill, dark.Fill)}};
                --cl-hover: {{Both(light.Hover, dark.Hover)}};
                --cl-on-primary: {{Both(light.OnFill, dark.OnFill)}};
                --cl-link: {{Both(light.Text, dark.Text)}};
            }
            .cl-workspace{{accent}} {
                --cl-brand: {{Both(light.Fill, dark.Fill)}};
                --cl-brand-hover: {{Both(light.Hover, dark.Hover)}};
                --cl-on-brand: {{Both(light.OnFill, dark.OnFill)}};
                --cl-accent: {{Both(light.Text, dark.Text)}};
                --cl-accent-strong: {{Both(light.StrongText, dark.StrongText)}};
                --cl-selected: {{Both(light.Selected, dark.Selected)}};
            }
            .cl-workspace{{accent}} .cl-topbar { --cl-tint: {{brand.Tint}}; color: {{brand.OnColor}}; background: {{brand.Color}}; }
            .cl-accents label{{accent}} { --cl-brand: {{brand.Color}}; box-shadow: inset 0 0 0 1px var(--cl-border); }

            """;
    }

    private static string Both(string light, string dark) => $"light-dark({light}, {dark})";
}
