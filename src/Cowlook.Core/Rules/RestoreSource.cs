namespace Cowlook.Core.Rules;

/// <param name="Stored">
/// For <see cref="RestoreKind.LastVersion"/> the copy of cowlook's last write, if there is one. For
/// <see cref="RestoreKind.PreviousVersion"/> the version to return to.
/// </param>
public sealed record RestoreSource(RestoreKind Kind, StoredScript? Stored);
