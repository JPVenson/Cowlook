namespace Cowlook.Core.Contacts;

/// <summary>How a server stores distribution lists.</summary>
public enum ContactListFormat
{
    /// <summary>A card of the kind "group". Its members are named by their UID.</summary>
    Card,

    /// <summary>SOGo's own form. Its members are named by their resource, together with a name and an address.</summary>
    SogoList
}
