using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Text;
using NodaTime;

namespace Cowlook.Providers.Dav.Contacts;

internal sealed class ContactFileReader(IContactCardEditor editor) : IContactFileReader
{
    private const int MaxItems = 10_000;

    /// <summary>What the versions write in different ways. Everything else is the same in all of them.</summary>
    private static readonly string[] Translated = ["EMAIL", "TEL", "ADR", "URL", "BDAY", "PHOTO", "KIND"];

    public IReadOnlyList<ContactFileItem> Read(ReadOnlySpan<byte> content, ContactCardVersion version)
    {
        var text = ContentText.Decode(content);
        if (!text.Contains("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase) && ContactTable.Read(text) is { Count: > 0 } rows)
        {
            return rows.Count > MaxItems ? throw new ProviderException(ProviderErrorKind.LimitExceeded, "There are too many contacts in this file.")
                : [.. rows.Select(row => ToItem(row.Draft with { Uid = "cowlook-" + Hash(row.Row) }, version)).Where(item => item.Raw.Length <= ParseLimits.Stored.MaxLength).DistinctBy(item => item.Uid, StringComparer.Ordinal)];
        }

        var document = ContentDocument.Read(OldCard.JoinLines(text), ParseLimits.Feed, out var status);
        if (status == ParseStatus.TooLarge)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "The file is too large.");
        }

        var cards = document?.Root.Components.Where(ContactCardReader.IsCard).ToList() ?? [];
        if (cards.Count == 0)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "There is no contact in this file.");
        }

        if (cards.Count > MaxItems)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "There are too many contacts in this file.");
        }

        return [.. cards.Select(card => ToItem(OldCard.IsOne(card) ? OldCard.Translate(card) : card, version)).Where(item => item.Raw.Length <= ParseLimits.Stored.MaxLength)
            .DistinctBy(item => item.Uid, StringComparer.Ordinal).OrderBy(item => item.List is not null)];
    }

    private ContactFileItem ToItem(ContactDraft draft, ContactCardVersion version) =>
        new(draft.Uid, Hash(draft.Uid), editor.Create(draft, version, SystemClock.Instance.GetCurrentInstant()));

    private ContactFileItem ToItem(ContentComponent card, ContactCardVersion version)
    {
        var contact = ContactCardReader.Read(card);

        // Many programs leave the UID out. Then the content has to do, and somebody who has changed since is somebody new.
        var uid = contact.Uid ?? "cowlook-" + Hash(ContentDocument.Create(card).Write());
        var name = Hash(uid);
        if (contact.Kind == ContactKind.List)
        {
            return new(uid, name, "", new(uid, contact.DisplayName, contact.Note, contact.Members));
        }

        var wanted = version == ContactCardVersion.V4 ? "4.0" : "3.0";
        if (card.Find("VERSION")?.Value.Trim() != wanted)
        {
            return new(uid, name, Translate(card, contact, uid, wanted));
        }

        if (contact.Uid is null)
        {
            card.Set(ContentLine.CreateText("UID", uid));
        }

        if (card.Find("FN") is null)
        {
            card.Set(ContentLine.CreateText("FN", contact.DisplayName));
        }

        return new(uid, name, ContentDocument.Create(card).Write());
    }

    private string Translate(ContentComponent card, Contact contact, string uid, string version)
    {
        var translated = card.Clone();
        translated.RemoveAll(Translated);
        translated.Set(ContentLine.Create("VERSION", version));
        translated.Set(ContentLine.CreateText("UID", uid));
        if (contact.Kind == ContactKind.Organization && version == "3.0")
        {
            translated.Set(ContentLine.Create("X-ABSHOWAS", "COMPANY"));
        }

        var photo = card.Find("PHOTO") is { } line ? ContactCardReader.ReadPhotoBytes(line) : null;
        return editor.Update(ContentDocument.Create(translated).Write(), new()
        {
            DisplayName = contact.DisplayName,
            Emails = contact.Emails,
            Phones = contact.Phones,
            Addresses = contact.Addresses,
            WebAddresses = contact.WebAddresses,
            Birthday = new(contact.Birthday),
            Photo = photo is not null && Core.Rendering.RasterImage.Detect(photo) is not null ? photo : null
        }, SystemClock.Instance.GetCurrentInstant());
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}
