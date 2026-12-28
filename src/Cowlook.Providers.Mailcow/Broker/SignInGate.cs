using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>Who may have an app password. mailcow shows some of these conditions only as a dialog, so they are checked here.</summary>
internal sealed class SignInGate(IMailcowApi api, BackEndOptions backEnd)
{
    /// <exception cref="SignInRefusedException">The mailbox must not sign in.</exception>
    public async Task<MailcowMailbox> RequireAsync(string? address, CancellationToken cancellationToken)
    {
        if (address is null)
        {
            throw new SignInRefusedException(SignInReasons.NoMailbox);
        }

        if (!IsAllowed(address))
        {
            throw new SignInRefusedException(SignInReasons.NotAllowed);
        }

        var mailbox = await FindUsableAsync(address, cancellationToken)
            ?? throw new SignInRefusedException(SignInReasons.MailboxInactive);
        return mailbox.MustChangePassword ? throw new SignInRefusedException(SignInReasons.PasswordChangeRequired) : mailbox;
    }

    /// <returns>The mailbox, or null if nobody may use it now.</returns>
    public async Task<MailcowMailbox?> FindUsableAsync(string address, CancellationToken cancellationToken) =>
        IsAllowed(address)
        && await api.FindMailboxAsync(address, cancellationToken) is { IsActive: true, IsShared: false } mailbox
        && await api.IsDomainActiveAsync(mailbox.Domain, cancellationToken)
            ? mailbox
            : null;

    private bool IsAllowed(string address)
    {
        if (backEnd.AllowedUsers is not { } allowed)
        {
            return true;
        }

        var domain = address[(address.LastIndexOf('@') + 1)..];
        return allowed.Any(entry => entry.Contains('@', StringComparison.Ordinal)
            ? entry == address
            : entry.StartsWith("*.", StringComparison.Ordinal) ? domain.EndsWith(entry[1..], StringComparison.Ordinal) : entry == domain);
    }
}
