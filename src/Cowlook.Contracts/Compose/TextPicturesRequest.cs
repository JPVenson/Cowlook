using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Addresses">Where the pictures of a text are that somebody writes. A browser must not ask there itself.</param>
public sealed record TextPicturesRequest([Required, MaxItems(TextPicturesRequest.MaxCount)] IReadOnlyList<string> Addresses)
{
    public const int MaxCount = 100;
}
