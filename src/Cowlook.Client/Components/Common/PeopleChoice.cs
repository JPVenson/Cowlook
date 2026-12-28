using Cowlook.Contracts;

namespace Cowlook.Client.Components.Common;

/// <param name="People">Whom the choice adds.</param>
/// <param name="Group">The distribution list, or null for one person.</param>
public sealed record PeopleChoice(IReadOnlyList<MailAddress> People, PeopleGroup? Group = null);
