namespace Cowlook.Core.Diagnostics;

/// <summary>Writes down what cowlook and a mail server say to each other about a few mailboxes the operator has named (D-53).</summary>
public interface IProtocolTrace
{
    /// <param name="mailbox">The name cowlook signs in with.</param>
    /// <returns>For one connection, or null if nobody asked for this mailbox.</returns>
    ITraceWriter? Open(string mailbox, string protocol);
}
