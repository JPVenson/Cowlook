using Cowlook.Core.Configuration;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Components;

public sealed partial class Login
{
    [Inject] private IWebHostEnvironment Environment { get; set; } = default!;
    [Inject] private IStringLocalizer<Login> Text { get; set; } = default!;
    [Inject] private UiOptions Ui { get; set; } = default!;
    [Inject] private CowlookOptions Options { get; set; } = default!;
    [CascadingParameter] private HttpContext Context { get; set; } = default!;

    private string? ReturnPath => Context.Request.Query["returnPath"] is [{ Length: > 0 and <= 1024 } path] ? path : null;

    /// <summary>Whether this browser went to mailcow within the last minutes and never came back.</summary>
    private bool IsUnfinished => CorrelationCookie.Read(Context, Options.Security) is not null;
}
