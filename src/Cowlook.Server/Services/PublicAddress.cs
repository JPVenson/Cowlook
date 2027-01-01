using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services;

/// <summary>
/// The address under which the person is here, for links in what they get to see: their session is good for that one only. It is always one the
/// operator has named. Where nobody is, as in a job, it is <see cref="HostingOptions.PublicUrl"/>.
/// </summary>
public sealed class PublicAddress(HostingOptions hosting)
{
    public Uri Value { get; set; } = hosting.PublicUrl;

    public string Origin => HostingOptions.OriginOf(Value);

    public bool IsHttps => Value.Scheme == Uri.UriSchemeHttps;

    /// <summary>A state for a provider that remembers this address.</summary>
    public string Mark(string state) => ReturnRelay.Mark(state, Value, hosting);

    /// <returns>Where the browser has to go with the answer of a provider, or null if it is there.</returns>
    public Uri? FindOrigin(string? state) => ReturnRelay.FindTarget(state, Value, hosting);
}
