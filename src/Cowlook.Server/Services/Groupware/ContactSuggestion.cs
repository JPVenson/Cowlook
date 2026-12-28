namespace Cowlook.Server.Services.Groupware;

/// <param name="Address">Null for a distribution list.</param>
/// <param name="Kind"><c>contact</c>, <c>directory</c> or <c>list</c>, as in the API.</param>
/// <param name="Rank">
/// How well it fits: 3 if the name begins with the text, 2 if a word of the name or the local part does, 1 if only the domain does. To be
/// combined with the ranking of people somebody has written to (architecture/09, 13.4).
/// </param>
/// <param name="Members">Addresses of a distribution list.</param>
public sealed record ContactSuggestion(
    Guid ContactId, Guid AccountId, string Name, string? Address, string Kind, int Rank, IReadOnlyList<ContactSuggestionMember> Members);
