namespace Cowlook.Core.Configuration;

/// <summary>Switches that weaken a protection. They exist in Development only.</summary>
public sealed record SecurityOptions(bool AllowInsecureCookies, bool ReportOnlyContentPolicy);
