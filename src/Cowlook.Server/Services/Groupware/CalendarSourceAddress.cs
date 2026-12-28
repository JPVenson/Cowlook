using Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Reads the address of a calendar as a person enters it.</summary>
internal static class CalendarSourceAddress
{
    /// <returns>Null if nothing can be read there: another scheme, a password in the address, or no encryption where it is needed.</returns>
    public static Uri? Read(string text, CalendarSourceKind kind)
    {
        text = text.Trim();
        foreach (var scheme in new[] { "webcal://", "webcals://" })
        {
            text = text.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? "https://" + text[scheme.Length..] : text;
        }

        text = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var address) || address.Host.Length == 0 || address.UserInfo.Length != 0)
        {
            return null;
        }

        // A password never leaves this machine unencrypted. A public calendar may, if its owner offers nothing better.
        var isUsable = address.Scheme == Uri.UriSchemeHttps
            || (address.Scheme == Uri.UriSchemeHttp && (address.IsLoopback || (kind == CalendarSourceKind.Web && address.IsDefaultPort)));
        return !isUsable ? null : new UriBuilder(address) { Fragment = "", Query = kind == CalendarSourceKind.Web ? address.Query : "" }.Uri;
    }
}
