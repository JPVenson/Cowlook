namespace Cowlook.Core.Broker;

public sealed class BrokerUnavailableException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>The broker works but knows nothing of what it was asked for.</summary>
    public bool IsMissing { get; init; }
}
