namespace Cowlook.Core.Providers;

public interface IGroupwareProviderFactory
{
    /// <param name="backEndId">The server that gets the credential of the account.</param>
    /// <exception cref="ProviderException">This server has no calendars and contacts.</exception>
    IGroupwareProviders Open(string backEndId, GroupwareAccount account);
}
