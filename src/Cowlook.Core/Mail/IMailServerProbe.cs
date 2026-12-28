namespace Cowlook.Core.Mail;

/// <summary>Finds out whether the services of the mail server can be reached at all. It signs nobody in.</summary>
public interface IMailServerProbe
{
    Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken);
}
