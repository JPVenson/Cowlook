namespace Cowlook.Contracts;

/// <param name="Items">Whoever writes most comes first, 200 at most.</param>
public sealed record NewsletterList(IReadOnlyList<Newsletter> Items);
