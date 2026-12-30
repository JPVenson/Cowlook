using System.Reflection;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services;

internal static class BuildInfo
{
    private static readonly Assembly Self = typeof(BuildInfo).Assembly;

    /// <summary>The version as it was given to the build, without the commit.</summary>
    private static readonly string Name = Self.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    /// <summary>Whether this is a version such as 1.0.3-rc.1. The numbers alone do not tell it from the release it comes before.</summary>
    public static readonly bool IsPreRelease = Name.Contains('-', StringComparison.Ordinal);

    public static readonly string Id = IsPreRelease ? Name : Self.GetName().Version?.ToString() ?? "dev";

    /// <summary>As the tag of the image has it: three numbers.</summary>
    public static readonly Version Version = Self.GetName().Version is { } version ? new(version.Major, version.Minor, version.Build) : new(0, 0, 0);

    /// <summary>The tag an installation follows: the first two numbers, or a pre-release itself, because no other tag leads to it.</summary>
    public static readonly string FollowedTag = IsPreRelease ? Name : Version.ToString(2);

    /// <summary>The image this build was published as, or null if it was not published to a registry.</summary>
    public static readonly ImageReference? Image =
        ImageReference.TryParse(Self.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(entry => entry.Key == "Image")?.Value ?? "", out var image) ? image : null;
}
