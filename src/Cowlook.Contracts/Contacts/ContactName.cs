using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>The parts of a name.</summary>
/// <param name="Given">First name.</param>
/// <param name="Family">Last name.</param>
/// <param name="Additional">Middle names.</param>
/// <param name="Prefix">Such as "Dr.".</param>
/// <param name="Suffix">Such as "Jr.".</param>
public sealed record ContactName(
    [StringLength(100)] string? Given = null,
    [StringLength(100)] string? Family = null,
    [StringLength(100)] string? Additional = null,
    [StringLength(50)] string? Prefix = null,
    [StringLength(50)] string? Suffix = null)
{
    /// <summary>What the parts of a name probably are that somebody wrote in one piece: "Carter, Ben" as well as "Ben Carter".</summary>
    /// <returns>Null for no name, and for an address in its place.</returns>
    public static ContactName? Guess(string? text)
    {
        if (text?.Trim().Trim('"') is not { Length: > 0 } name || name.Contains('@', StringComparison.Ordinal))
        {
            return null;
        }

        var (family, given) = name.Split(',', 2, StringSplitOptions.TrimEntries) is [var last, var first] ? (last, first)
            : name.LastIndexOf(' ') is var space and > 0 ? (name[(space + 1)..], name[..space].Trim()) : (name, "");
        return new(given.Length == 0 ? null : given, family.Length == 0 ? null : family);
    }
}
