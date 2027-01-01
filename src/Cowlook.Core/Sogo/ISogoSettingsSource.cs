using Cowlook.Core.Providers;

namespace Cowlook.Core.Sogo;

/// <summary>
/// Asks SOGo itself for the settings of a mailbox. mailcow gives them out only if the operator has added a file to its web server
/// (architecture/02, section 5.3); otherwise nobody here sees them.
/// </summary>
public interface ISogoSettingsSource
{
    /// <returns>Null if SOGo does not give them out or does not answer.</returns>
    Task<SogoSettings?> FindAsync(string backEndId, GroupwareCredential credential, CancellationToken cancellationToken);
}
