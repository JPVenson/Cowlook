using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Mailcow.Api;

/// <summary>Whether mailcow accepts the two secrets of the broker. It changes nothing there.</summary>
internal sealed class MailcowProbe(IMailcowApi api, MailcowOAuthClient oauth, BackEndOptions backEnd) : IMailServerProbe
{
    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken) =>
    [
        // One after the other: mailcow counts a refused key as a failed sign-in, and neither has to be fast.
        await ProbeAsync("mailcow API", api.CheckWriteAccessAsync, ProbeFailure.KeyRefused, cancellationToken),

        // A code that nobody was given. mailcow looks at the client first and then says that it does not know the code.
        await ProbeAsync("mailcow OAuth2", token => oauth.RedeemAsync("cowlook-check", token), ProbeFailure.ClientRefused, cancellationToken)
    ];

    private async Task<ServiceProbe> ProbeAsync(string service, Func<CancellationToken, Task> ask, ProbeFailure refusal, CancellationToken cancellationToken)
    {
        var address = backEnd.WebUrl;
        var shown = ProbeReport.Describe(address, backEnd.Web);
        try
        {
            await ask(cancellationToken);
            return new(service, shown);
        }
        catch (MailcowRefusedException exception)
        {
            return new(service, shown, exception.Message, refusal);
        }
        catch (MailcowUnavailableException exception) when (exception.InnerException is null)
        {
            return new(service, shown, exception.Message, ProbeFailure.Unexpected);
        }
        catch (MailcowUnavailableException exception)
        {
            return await ProbeReport.ExplainAsync(service, address, backEnd.Web, exception, cancellationToken);
        }
    }
}
