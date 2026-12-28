using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Contacts;

internal sealed class ContactCardParser : IContactCardParser
{
    public ParsedContact Parse(string raw, ParseLimits limits)
    {
        var document = ContentDocument.Read(raw, limits, out var status);
        var card = document?.Root.Components.FirstOrDefault(ContactCardReader.IsCard);
        return card is null ? new(status == ParseStatus.TooLarge ? status : ParseStatus.Failed, null) : new(status, ContactCardReader.Read(card));
    }

    public byte[]? ReadPhoto(string raw, ParseLimits limits)
    {
        var card = ContentDocument.Read(raw, limits, out _)?.Root.Components.FirstOrDefault(ContactCardReader.IsCard);
        return card?.Find("PHOTO") is { } photo ? ContactCardReader.ReadPhotoBytes(photo) : null;
    }
}
