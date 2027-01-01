using Cowlook.Core.Configuration;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Server.Components;

/// <summary>Logo and name on the pages that work without a session.</summary>
public sealed partial class Brand
{
    [Inject] private UiOptions Ui { get; set; } = default!;
    [Inject] private BrandAssets Look { get; set; } = default!;
}
