using Cowlook.Contracts;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services;

/// <summary>Where the pages of a mail server are (specs/ui-04, section 13). The names of the tabs are those of mailcow 2026-12.</summary>
internal static class MailServerLinks
{
    public static AccountLinks Create(BackEndOptions backEnd, string address)
    {
        if (!backEnd.IsMailcow)
        {
            return new();
        }

        // Short addresses of SOGo lead back to cowlook where the operator has set up the redirect (architecture/02, section 4.4).
        return new(At("user"), At("user#tab-user-auth"), At("user#AppPasswds"), backEnd.Mailcow.AppPasswordName, At("user#Spamfilter"), At("quarantine"), At($"SOGo/so/{Uri.EscapeDataString(address)}/Mail/view"),
            At($"SOGo/so/{Uri.EscapeDataString(address)}/Calendar/view"));

        string At(string path) => new Uri(backEnd.WebUrl, path).AbsoluteUri;
    }
}
