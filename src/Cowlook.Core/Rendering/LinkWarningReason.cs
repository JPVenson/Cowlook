namespace Cowlook.Core.Rendering;

public enum LinkWarningReason
{
    /// <summary>The visible text looks like an address on another host.</summary>
    TextHostMismatch,

    /// <summary>The internationalised host mixes scripts or imitates Latin letters.</summary>
    ConfusableHost,

    /// <summary>The host is a literal IP address.</summary>
    IpHost,

    /// <summary>The address contains user information, which can imitate a host.</summary>
    UserInfo
}
