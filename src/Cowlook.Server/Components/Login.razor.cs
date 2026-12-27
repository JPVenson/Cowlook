using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Components;

public sealed partial class Login
{
    [Inject] private IWebHostEnvironment Environment { get; set; } = default!;
    [Inject] private IStringLocalizer<Login> Text { get; set; } = default!;
    [Inject] private UiOptions Ui { get; set; } = default!;
}
