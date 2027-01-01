using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A coloured label for messages.</summary>
/// <param name="Keyword">How it is stored with the message at the mail server, where other programs see it too. In lower case.</param>
/// <param name="Name">Null for one of the usual five, which every client names in its own language.</param>
/// <param name="Color">As <c>#RRGGBB</c>.</param>
public sealed record Category(
    [Required, RegularExpression(Category.KeywordPattern)] string Keyword,
    [StringLength(50)] string? Name,
    [Required, RegularExpression("^#[0-9a-fA-F]{6}$")] string Color)
{
    public const string KeywordPattern = "^[$]?[a-z0-9_-]{1,40}$";
    public const int MaxFavourites = 30;
}
