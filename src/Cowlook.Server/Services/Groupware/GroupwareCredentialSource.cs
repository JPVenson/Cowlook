using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>The temporary app password of one account, read for every request and never kept (architecture/09, 5.1).</summary>
internal sealed partial class GroupwareCredentialSource(AccountScope scope, IServiceScopeFactory scopes, ILogger logger) : IGroupwareCredentialSource
{
    public async ValueTask<GroupwareCredential> GetAsync(CancellationToken cancellationToken)
    {
        await using var services = Open();
        return await FindAsync(services.ServiceProvider, cancellationToken) switch
        {
            null => throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "There is no app password for this account any more."),

            // Calendars and contacts are those of the own server. The password of another one has no business there, whoever asks.
            { } credential when credential.BackEndId != services.ServiceProvider.GetRequiredService<MailServers>().Own.Id =>
                throw new ProviderException(ProviderErrorKind.NotSupported, "An added mailbox has no calendars and contacts."),
            { } credential => new(credential.UserName, credential.Password)
        };
    }

    /// <summary>The broker can tell whether mailcow took the access away, or whether this is a disturbance.</summary>
    public async ValueTask ReportRejectedAsync(GroupwareCredential used, CancellationToken cancellationToken)
    {
        await using var services = Open();
        if (await FindAsync(services.ServiceProvider, cancellationToken) is not { } credential || credential.Password != used.Password)
        {
            return;
        }

        try
        {
            var check = await services.ServiceProvider.GetRequiredService<IBroker>().CheckAsync(credential.GrantId, cancellationToken);
            if (check is { IsInOrder: false, EndReason: { } reason })
            {
                await services.ServiceProvider.GetRequiredService<IAccessService>().EndAsync(scope, credential.GrantId, reason, cancellationToken);
            }
        }
        catch (BrokerUnavailableException exception)
        {
            LogBroker(scope.AccountId.Value, exception.Message);
        }
    }

    private AsyncServiceScope Open()
    {
        var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(scope));
        return services;
    }

    private Task<BackEndCredential?> FindAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(scope, cancellationToken);

    [LoggerMessage(722, LogLevel.Warning, "The refused access of account {AccountId} cannot be checked: {Reason}")]
    private partial void LogBroker(Guid accountId, string reason);
}
