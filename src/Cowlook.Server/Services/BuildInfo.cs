using System.Reflection;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services;

internal static class BuildInfo
{
    private static readonly Assembly Self = typeof(BuildInfo).Assembly;

    public static readonly string Id = Self.GetName().Version?.ToString() ?? "dev";

    /// <summary>As the tag of the image has it: three numbers.</summary>
    public static readonly Version Version = Self.GetName().Version is { } version ? new(version.Major, version.Minor, version.Build) : new(0, 0, 0);

    /// <summary>The image this build was published as, or null if it was not published to a registry.</summary>
    public static readonly ImageReference? Image =
        ImageReference.TryParse(Self.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(entry => entry.Key == "Image")?.Value ?? "", out var image) ? image : null;
}
