using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Finds people in the address books for a recipient field. It reads the store only, so it can be asked with every key.</summary>
public interface IContactSuggestions
{
    /// <param name="text">What somebody has typed so far. Every word has to be the beginning of a word of the name or of the address.</param>
    /// <returns>The best ones first, each address once.</returns>
    Task<IReadOnlyList<ContactSuggestion>> SuggestAsync(PrincipalScope scope, string text, int limit, CancellationToken cancellationToken);
}
