using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>Opens a connection and logs in.</summary>
internal delegate Task<IManageSieveClient> ManageSieveConnector(FilterAccount account, CancellationToken cancellationToken);
