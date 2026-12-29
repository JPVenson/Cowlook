using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;

namespace Cowlook.Server.Services.Development;

/// <remarks>
/// The password takes the place of the app password that the broker creates at mailcow. From there on everything is as in
/// production.
/// </remarks>
internal sealed class DevelopmentSignInService(IMailStoreFactory stores, IMailboxSignInService mailboxes, MailServers servers) : IDevelopmentSignInService
{
    public async Task<CreatedSession?> SignInAsync(string address, string password, SessionRequest request, CancellationToken cancellationToken)
    {
        await using var store = stores.Create();
        try
        {
            await store.ConnectAsync(new BackEndCredential(address, password, GrantId: "check", servers.Own.Id), cancellationToken);
        }
        catch (CredentialRefusedException)
        {
            return null;
        }

        return await mailboxes.SignInAsync(
            new(address, DisplayName: null, MailboxCreatedAt: "development", $"development-{address}", password), request, cancellationToken);
    }
}
