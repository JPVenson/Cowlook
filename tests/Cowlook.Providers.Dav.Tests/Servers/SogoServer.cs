using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>The tests against SOGo run one after the other: others use the same server, and it has few workers.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SogoServer
{
    public const string Name = "SOGo";
}
