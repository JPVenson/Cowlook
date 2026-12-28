namespace Cowlook.Core.Mail;

/// <summary>Finds out whether services of the mail server can be reached at all. It signs nobody in. There is one for each group of them.</summary>
public interface IMailServerProbe
{
    Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken);
}
