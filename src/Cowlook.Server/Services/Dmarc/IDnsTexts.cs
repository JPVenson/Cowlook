namespace Cowlook.Server.Services.Dmarc;

internal interface IDnsTexts
{
    /// <returns>None if the name does not exist or has no text, and null if nobody answers.</returns>
    Task<IReadOnlyList<string>?> FindAsync(string name, CancellationToken cancellationToken);
}
