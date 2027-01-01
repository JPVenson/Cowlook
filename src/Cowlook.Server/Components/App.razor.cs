using System.Globalization;
using Cowlook.Core.Configuration;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Server.Components;

public sealed partial class App
{
    private static readonly InteractiveWebAssemblyRenderMode Browser = new(prerender: false);

    [Inject] private UiOptions Ui { get; set; } = default!;
    [Inject] private BrandAssets Look { get; set; } = default!;
    [CascadingParameter] private HttpContext Context { get; set; } = default!;

    /// <summary>The page if it is one that works without a session, otherwise null.</summary>
    private Type? PublicPage => ResponseHeadersMiddleware.FindPage(Context) is { } page && (page == typeof(Login) || page == typeof(SignedOut) || page == typeof(Leave)) ? page : null;

    /// <summary>Null on the pages that nobody has signed in to see.</summary>
    private PageContext? Page => Context.Features.Get<PageContext>();

    private string Language => Page?.Language is "de" or "en" ? Page.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
