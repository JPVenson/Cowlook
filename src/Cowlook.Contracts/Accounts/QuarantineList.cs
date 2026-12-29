namespace Cowlook.Contracts;

/// <param name="Items">The latest first.</param>
public sealed record QuarantineList(IReadOnlyList<QuarantineItem> Items);
