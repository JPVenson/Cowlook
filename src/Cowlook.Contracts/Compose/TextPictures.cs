namespace Cowlook.Contracts;

/// <param name="Urls">Where cowlook shows them, in the order of the question. They work for one person and end after a while. Null for what is not shown.</param>
public sealed record TextPictures(IReadOnlyList<string?> Urls);
