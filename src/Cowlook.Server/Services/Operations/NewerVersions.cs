using System.Globalization;
using System.Text.RegularExpressions;

namespace Cowlook.Server.Services.Operations;

/// <summary>What the tags of the image offer beyond the version that runs.</summary>
/// <param name="Fix">The newest one of the same minor version. The usual tag follows it.</param>
/// <param name="Release">The newest one of a later minor version. Somebody has to decide for it.</param>
internal sealed partial record NewerVersions(Version? Fix, Version? Release)
{
    public bool IsNone => Fix is null && Release is null;

    /// <summary>Only tags of three numbers are versions. The others move, or are builds that nobody has released.</summary>
    /// <param name="isPreRelease">Whether <paramref name="own"/> has not been released yet. Its release is newer then, and no tag moves there by itself.</param>
    public static NewerVersions Find(IEnumerable<string> tags, Version own, bool isPreRelease = false)
    {
        var newer = tags.Where(tag => VersionPattern().IsMatch(tag)).Select(tag => Version.Parse(tag)).Where(version => version > own || (isPreRelease && version == own))
            .ToLookup(version => !isPreRelease && (version.Major, version.Minor) == (own.Major, own.Minor));
        return new(newer[true].Max(), newer[false].Max());
    }

    public override string ToString() => string.Join("; ", new[]
    {
        Fix is null ? null : string.Create(CultureInfo.InvariantCulture, $"{Fix} corrects this version, get it with \"docker compose pull\" and \"docker compose up -d\""),
        Release is null ? null : string.Create(CultureInfo.InvariantCulture, $"{Release} is a new version, for which the tag of the image in .env has to change")
    }.OfType<string>());

    [GeneratedRegex(@"^(0|[1-9][0-9]{0,5})(\.(0|[1-9][0-9]{0,5})){2}\z")]
    private static partial Regex VersionPattern();
}
