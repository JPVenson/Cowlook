namespace Cowlook.Server.Services;

internal static class BuildInfo
{
    public static readonly string Id = typeof(BuildInfo).Assembly.GetName().Version?.ToString() ?? "dev";
}
