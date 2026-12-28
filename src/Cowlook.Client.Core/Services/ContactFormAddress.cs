using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>One postal address of a <see cref="ContactForm"/>.</summary>
public sealed class ContactFormAddress
{
    public string Street { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string City { get; set; } = "";
    public string Region { get; set; } = "";
    public string Country { get; set; } = "";

    /// <summary><c>home</c>, <c>work</c> or <c>other</c>.</summary>
    public string Use { get; set; } = "home";

    /// <summary>A name another program gave it. It goes when another use is chosen.</summary>
    public string? Label { get; set; }

    /// <summary>The address as it came. It has parts the form does not show, and they must not get lost.</summary>
    private ContactAddress? Origin { get; init; }

    public static ContactFormAddress From(ContactAddress address) => new()
    {
        Street = address.Street ?? "", PostalCode = address.PostalCode ?? "", City = address.City ?? "", Region = address.Region ?? "", Country = address.Country ?? "",
        Use = address.Use, Label = address.Label, Origin = address
    };

    /// <returns>Null if there is nothing in it.</returns>
    public ContactAddress? ToAddress()
    {
        var address = new ContactAddress(Clean(Street), Clean(PostalCode), Clean(City), Clean(Region), Clean(Country), Origin?.PostOfficeBox, Origin?.Extension, Use, Origin?.IsPreferred ?? false, Label);
        return address with { Use = "other", IsPreferred = false, Label = null } == new ContactAddress() ? null : address;
    }

    private static string? Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").Trim();
}
