using NodaTime;

namespace Cowlook.Core.Contacts;

/// <summary>Changes the text of a contact. Only the lines an edit touches change, apart from the time of the change.</summary>
public interface IContactCardEditor
{
    string Create(ContactDraft draft, ContactCardVersion version, Instant now);

    /// <summary>An edit that changes nothing returns the text it was given.</summary>
    /// <exception cref="FormatException">The text is no contact that can be changed safely.</exception>
    string Update(string raw, ContactPatch patch, Instant now);
}
