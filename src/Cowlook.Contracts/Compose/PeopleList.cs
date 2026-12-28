namespace Cowlook.Contracts;

/// <param name="Groups">Distribution lists that fit as well.</param>
public sealed record PeopleList(IReadOnlyList<MailAddress> Items, IReadOnlyList<PeopleGroup> Groups);
