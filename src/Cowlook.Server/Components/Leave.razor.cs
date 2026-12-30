using Cowlook.Core.Configuration;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Components;

/// <summary>Stands between a message and a link that does not lead where it seems to (specs/ui-02, section 9.8).</summary>
public sealed partial class Leave
{
    [Inject] private IStringLocalizer<Login> Text { get; set; } = default!;
    [Inject] private UiOptions Ui { get; set; } = default!;
    [Inject] private IServiceProvider Services { get; set; } = default!;
    [CascadingParameter] private HttpContext Context { get; set; } = default!;

    private LeaveLink? Link { get; set; }

    /// <summary>As the network knows it, so that letters of other alphabets show.</summary>
    private string Host => new Uri(Link!.Address).IdnHost;

    protected override void OnInitialized() => Link = Services.GetRequiredService<LeaveAddress>().Read(Context.Request.Query["to"]);
}
