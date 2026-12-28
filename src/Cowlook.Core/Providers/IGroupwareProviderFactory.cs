namespace Cowlook.Core.Providers;

public interface IGroupwareProviderFactory
{
    IGroupwareProviders Open(GroupwareAccount account);
}
