namespace Cowlook.Contracts;

/// <param name="Kinds">One entry for each kind of which the sender has a key, the one that is used first.</param>
public sealed record KeyCheck(IReadOnlyList<KeyCheckKind> Kinds);
