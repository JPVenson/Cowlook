using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Address">
/// A new one is a web page (<c>http</c> or <c>https</c>, which is added if it is missing). One that another program has stored can be something
/// else and is sent back as it came.
/// </param>
/// <param name="Use"><c>home</c>, <c>work</c> or <c>other</c>.</param>
/// <param name="Label">A name of its own instead of <paramref name="Use"/>, as some phones write it.</param>
public sealed record ContactWebAddress(
    [Required, StringLength(ContactWebAddress.MaxLength, MinimumLength = 1)] string Address,
    [AllowedValues("home", "work", "other")] string Use = "other",
    bool IsPreferred = false,
    [StringLength(100)] string? Label = null)
{
    public const int MaxLength = 2000;

    /// <summary>The address of the web page somebody has typed, with its scheme.</summary>
    /// <returns>Null if it is none. Nothing else may become a link.</returns>
    public static string? Normalize(string text)
    {
        var address = text.Trim();
        address = address.Contains("://", StringComparison.Ordinal) ? address : $"https://{address}";
        return address.Length <= MaxLength && !address.Any(sign => char.IsWhiteSpace(sign) || char.IsControl(sign))
            && Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "http" or "https" && page is { Host.Length: > 0, UserInfo.Length: 0 } ? address : null;
    }
}
