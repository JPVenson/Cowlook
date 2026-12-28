using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <param name="Number">
/// Part of the handle under which the mail server remembers who got a reply. It rises when the reply is switched on or says
/// something else, so that everybody gets the new text at once.
/// </param>
internal sealed record ScriptReply(AutomaticReply Reply, int Number, ReplySender From);
