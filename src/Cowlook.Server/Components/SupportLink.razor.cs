using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Components;

/// <summary>Leads somebody who cannot sign in to the help of the organisation, if the operator named one.</summary>
public sealed partial class SupportLink
{
    [Inject] private IStringLocalizer<Login> Text { get; set; } = default!;
    [Inject] private UiOptions Ui { get; set; } = default!;
}
