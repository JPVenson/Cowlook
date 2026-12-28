namespace Cowlook.Contracts;

public sealed record PeopleList(IReadOnlyList<MailAddress> Items);
