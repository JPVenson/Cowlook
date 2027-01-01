namespace Cowlook.Contracts;

/// <param name="Address">The sender it belongs to.</param>
/// <param name="Text">How it reads, without its formatting.</param>
/// <param name="IsKnown">It was taken over already.</param>
public sealed record SogoImportSignature(string Address, string Text, bool HasPictures, bool IsKnown);
