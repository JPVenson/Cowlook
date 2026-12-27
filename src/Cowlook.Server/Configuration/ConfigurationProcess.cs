namespace Cowlook.Server.Configuration;

/// <summary>Both processes validate the whole file, but each checks only the secrets it needs.</summary>
internal enum ConfigurationProcess
{
    Server,
    Broker
}
