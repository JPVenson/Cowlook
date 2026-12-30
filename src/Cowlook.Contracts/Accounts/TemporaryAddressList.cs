namespace Cowlook.Contracts;

/// <param name="Items">The latest first.</param>
public sealed record TemporaryAddressList(IReadOnlyList<TemporaryMailAddress> Items);
