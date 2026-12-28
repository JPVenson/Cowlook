using Cowlook.Core.Providers;

namespace Cowlook.Core.Contacts;

/// <summary>Takes a file with contacts apart, as phones and mail programs write it. It is untrusted text.</summary>
public interface IContactFileReader
{
    /// <param name="version">The version every contact gets. Files are written in all of them.</param>
    /// <returns>Everybody once, and the lists behind the people they name.</returns>
    /// <exception cref="ProviderException">Kind Rejected if there is no contact in it, LimitExceeded if it is too large.</exception>
    IReadOnlyList<ContactFileItem> Read(ReadOnlySpan<byte> content, ContactCardVersion version);
}
