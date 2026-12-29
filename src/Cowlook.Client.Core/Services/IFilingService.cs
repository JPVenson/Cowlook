using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What happens to later mail as well, because the mail server does it by a rule.</summary>
public interface IFilingService
{
    /// <summary>Whether answers to this message, or to those it answers, are thrown away. False while the rules of its mailbox are not known.</summary>
    bool IsIgnored(MessageDetail message);

    /// <summary>Throws a conversation away, together with everything that is still to come. What the person has written themselves stays.</summary>
    /// <param name="ruleName">For the rule, if there is none yet.</param>
    /// <returns>Whether it is in force. If not, the messages stay where they are.</returns>
    Task<bool> IgnoreAsync(MessageSummary message, string ruleName);

    /// <summary>Brings the conversation back into the inbox.</summary>
    /// <returns>Whether later answers arrive again.</returns>
    Task<bool> StopIgnoringAsync(MessageSummary message);

    /// <summary>Puts mail of the sender into a folder from now on, and takes along what is in the folder of this message.</summary>
    /// <param name="ruleName">For the rule, if there is none yet for this folder.</param>
    /// <returns>Whether it is in force. If not, the messages stay where they are.</returns>
    Task<bool> AlwaysMoveAsync(MessageSummary message, Guid folderId, string ruleName);
}
