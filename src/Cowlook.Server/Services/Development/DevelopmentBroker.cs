using Cowlook.Contracts;
using Cowlook.Core.Broker;

namespace Cowlook.Server.Services.Development;

/// <summary>Stands in for the broker where no mailcow is: every password is in order, and nobody takes one away.</summary>
internal sealed class DevelopmentBroker : IBroker
{
    public Task<BrokerSignIn> SignInAsync(string code, IReadOnlyCollection<string> held, CancellationToken cancellationToken) =>
        throw new SignInRefusedException(SignInReasons.ConfigurationError);

    public Task<GrantSync> SyncAsync(IReadOnlyCollection<string> held, CancellationToken cancellationToken) => Task.FromResult(new GrantSync([], "ok"));

    public Task<GrantCheck> CheckAsync(string grantId, CancellationToken cancellationToken) => Task.FromResult(new GrantCheck(true, null));

    /// <summary>As in deploy/dev/postfix: everybody may send as themselves, and wildcard@ as anybody.</summary>
    public Task<MailboxDetails> GetMailboxAsync(string grantId, CancellationToken cancellationToken)
    {
        var address = grantId["development-".Length..];
        var domain = address[(address.LastIndexOf('@') + 1)..];
        return Task.FromResult(new MailboxDetails(null, [domain], address.StartsWith("wildcard@", StringComparison.Ordinal)
            ? [new(address, "ownAddress"), new($"*@{domain}", "catchAll"), new("*", "acl")]
            : [new(address, "ownAddress")]));
    }

    public Task ReleaseAsync(string grantId, CancellationToken cancellationToken) => Task.CompletedTask;
}
