using Cowlook.Core.Sessions;

namespace Cowlook.Core.Configuration;

/// <summary>
/// Everything under <c>Cowlook</c>, read and checked once at start. No member holds a secret, only the file it is in.
/// </summary>
/// <param name="BackEnd">Null only in Development, where the preview works without a mail server.</param>
public sealed record CowlookOptions(
    HostingOptions Hosting,
    SessionPolicy Session,
    BrokerOptions Broker,
    BackEndOptions? BackEnd,
    StorageOptions Storage,
    KeyRingOptions KeyRing,
    RetentionOptions Retention,
    ContentOptions Content,
    UiOptions Ui,
    SecurityOptions Security,
    DiagnosticsOptions Diagnostics,
    UpdateOptions Updates,
    NotificationOptions Notifications,
    PublishingOptions Publishing)
{
    /// <summary>Servers people may add accounts of.</summary>
    public IReadOnlyList<BackEndOptions> LinkableServers { get; init; } = [];
}
