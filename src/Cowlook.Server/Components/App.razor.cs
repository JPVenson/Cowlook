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
    [CascadingParameter] private HttpContext Context { get; set; } = default!;

    private bool IsLogin => ResponseHeadersMiddleware.FindPage(Context) == typeof(Login);

    /// <summary>Null on the login page, which nobody has signed in to see.</summary>
    private PageContext? Page => Context.Features.Get<PageContext>();

    private string Language => Page?.Language is "de" or "en" ? Page.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
