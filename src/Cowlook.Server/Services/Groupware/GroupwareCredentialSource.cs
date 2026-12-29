using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>The password of one account, read for every request and never kept (architecture/09, 5.1).</summary>
/// <param name="backEndId">The server the requests go to. No other one ever gets the password, whoever asks.</param>
internal sealed partial class GroupwareCredentialSource(AccountScope scope, string backEndId, IServiceScopeFactory scopes, ILogger logger) : IGroupwareCredentialSource
{
    public async ValueTask<GroupwareCredential> GetAsync(CancellationToken cancellationToken)
    {
        await using var services = Open();
        return await FindAsync(services.ServiceProvider, cancellationToken) switch
        {
            null => throw new ProviderException(ProviderErrorKind.AuthenticationUnavailable, "There is no password for this account any more."),
            { } credential when credential.BackEndId != backEndId => throw new ProviderException(ProviderErrorKind.NotSupported, "The password belongs to another server."),
            { } credential => new(credential.UserName, credential.Password)
        };
    }

    /// <summary>
    /// The broker can tell whether mailcow took the access away, or whether this is a disturbance. Of an added account nothing follows:
    /// many providers have passwords that are good for mail only.
    /// </summary>
    public async ValueTask ReportRejectedAsync(GroupwareCredential used, CancellationToken cancellationToken)
    {
        await using var services = Open();
        if (await FindAsync(services.ServiceProvider, cancellationToken) is not { } credential || credential.Password != used.Password)
        {
            return;
        }

        if (credential.IsToken)
        {
            await services.ServiceProvider.GetRequiredService<AccountTokens>().DiscardAsync(scope.AccountId, credential, cancellationToken);
            return;
        }

        if (backEndId != services.ServiceProvider.GetRequiredService<MailServers>().Own.Id)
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

    private async Task<BackEndCredential?> FindAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        try
        {
            return await services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(scope, cancellationToken, CredentialUse.Calendar);
        }
        catch (BackEndUnavailableException exception)
        {
            throw new ProviderException(ProviderErrorKind.Unreachable, exception.Message, innerException: exception);
        }
        catch (CredentialRefusedException exception)
        {
            throw new ProviderException(ProviderErrorKind.AuthenticationFailed, exception.Message, innerException: exception);
        }
    }

    [LoggerMessage(722, LogLevel.Warning, "The refused access of account {AccountId} cannot be checked: {Reason}")]
    private partial void LogBroker(Guid accountId, string reason);
}
