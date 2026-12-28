namespace Cowlook.Core.Contacts;

/// <summary>A new distribution list.</summary>
/// <param name="Members">Contacts of the same address book, named as the format wants it.</param>
public sealed record ContactListDraft(string Uid, string DisplayName, string? Note, IReadOnlyList<ContactMember> Members);
