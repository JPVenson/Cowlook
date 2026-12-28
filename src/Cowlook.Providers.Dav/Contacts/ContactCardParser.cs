using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Contacts;

internal sealed class ContactCardParser : IContactCardParser
{
    public ParsedContact Parse(string raw, ParseLimits limits)
    {
        try
        {
            var document = ContentDocument.Read(raw, limits, out var status);
            var card = document?.Root.Components.FirstOrDefault(ContactCardReader.IsCard);
            return card is null ? new(status == ParseStatus.TooLarge ? status : ParseStatus.Failed, null) : new(status, ContactCardReader.Read(card));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A card nobody can make sense of must not keep the others out of the address book.
            return new(ParseStatus.Failed, null);
        }
    }

    public byte[]? ReadPhoto(string raw, ParseLimits limits)
    {
        var card = ContentDocument.Read(raw, limits, out _)?.Root.Components.FirstOrDefault(ContactCardReader.IsCard);
        return card?.Find("PHOTO") is { } photo ? ContactCardReader.ReadPhotoBytes(photo) : null;
    }
}
