namespace Cowlook.Contracts;

/// <summary>A distribution list of an address book. It has no address, so its members are what a message goes to.</summary>
/// <param name="Members">Those with an address.</param>
public sealed record PeopleGroup(string Name, IReadOnlyList<MailAddress> Members);
