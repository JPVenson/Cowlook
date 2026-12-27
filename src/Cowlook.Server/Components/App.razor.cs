using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Server;
using Cowlook.Server;

namespace Cowlook.Server.Components;

public partial class App
{
    private static readonly InteractiveWebAssemblyRenderMode Browser = new(prerender: false);
    [CascadingParameter] private HttpContext Context { get; set; } = default!;
    private bool LoginPage => Context.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>()?.Type == typeof(Login);
    private string Language => Context.Items[PageProtection.Language] is string lang and ("de" or "en")
        ? lang : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
