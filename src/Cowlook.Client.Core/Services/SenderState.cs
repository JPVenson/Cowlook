namespace Cowlook.Client.Core.Services;

/// <summary>What is known about the address in the From field.</summary>
public enum SenderState
{
    Confirmed,
    Checking,

    /// <summary>The mail server could not be asked. It decides when the message is sent.</summary>
    Unverified,
    Denied
}
