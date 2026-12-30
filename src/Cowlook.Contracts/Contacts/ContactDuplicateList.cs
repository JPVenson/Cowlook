namespace Cowlook.Contracts;

/// <param name="Items">100 at most.</param>
public sealed record ContactDuplicateList(IReadOnlyList<ContactDuplicates> Items);
