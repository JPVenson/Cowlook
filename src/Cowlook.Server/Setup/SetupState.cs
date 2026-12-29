namespace Cowlook.Server.Setup;

/// <summary>What the files say, whoever has written them.</summary>
/// <param name="BackEndId">Part of the redirect address.</param>
/// <param name="HasClientId">Whether there is another one than that of the example.</param>
internal sealed record SetupState(string Host, string MailcowHost, string MailcowAddress, string Bind, string BrokerSubnet, string BackEndId, bool HasClientId)
{
    public bool IsMailcowHere => MailcowAddress == SetupSettings.ThisHost;

    /// <summary>A proxy of the operator reaches a port of this host. mailcow's nginx is in a container and needs an address of the bridge.</summary>
    public bool HasOwnProxy => Bind.StartsWith("127.", StringComparison.Ordinal);

    public string RedirectAddress => $"https://{Host}/auth/oauth/{BackEndId}/callback";
}
