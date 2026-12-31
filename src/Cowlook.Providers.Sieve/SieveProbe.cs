using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;

namespace Cowlook.Providers.Sieve;

/// <summary>
/// Connects as for the rules of somebody and ends before the password. The encryption begins only after a command here, so a greeting alone
/// would say nothing about the certificate.
/// </summary>
/// <param name="label">Tells the servers apart if there are several.</param>
internal sealed class SieveProbe(BackEndOptions server, EndpointOptions endpoint, string label) : IMailServerProbe
{
    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken)
    {
        var (service, name) = ($"sieve{label}", $"{endpoint.Host}:{endpoint.Port}");
        var account = FilterAccount.Create(new(Guid.Empty), server, endpoint, _ => throw new InvalidOperationException("Nobody signs in here."));
        try
        {
            await using var client = await ManageSieveClient.ConnectAsync(account, ManageSieveLimits.Default, TimeProvider.System, cancellationToken);
            return [new(service, name)];
        }
        catch (ManageSieveException exception) when (exception.Error == ManageSieveError.Protocol)
        {
            return [new(service, name, "something else answers there", ProbeFailure.Unexpected)];
        }
        catch (ManageSieveException exception) when (exception.InnerException is null)
        {
            return [new(service, name, exception.Message, exception.Error == ManageSieveError.Unavailable ? ProbeFailure.NoConnection : ProbeFailure.Unexpected)];
        }
        catch (ManageSieveException exception)
        {
            return [await ProbeReport.ExplainAsync(service, endpoint.Host, endpoint.Port, account.Endpoint.ServerName!, exception, cancellationToken)];
        }
    }
}
