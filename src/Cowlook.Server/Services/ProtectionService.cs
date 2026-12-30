using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

internal sealed class ProtectionService(OwnMailbox mailbox, IBroker broker) : IProtectionService
{
    public async Task<MailProtection> GetAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        return await ReadAsync(grantId, cancellationToken);
    }

    public async Task<MailProtection> ChangeAsync(PrincipalScope scope, Guid accountId, MailProtectionPatch patch, CancellationToken cancellationToken)
    {
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        if (!await OwnMailbox.AskAsync(() => broker.ChangeProtectionAsync(grantId, patch, cancellationToken)))
        {
            throw patch.Sender is null ? new RequestRefusedException(ProblemCodes.AccessEnded) : new(ProblemCodes.ValidationFailed, "sender: this is no address and no domain, or there are too many.");
        }

        await mailbox.NoteAsync(account, AuditEvents.ProtectionChanged, Describe(patch));
        return await ReadAsync(grantId, cancellationToken);
    }

    private static bool IsOffered(MailcowOptions options) => options.OffersSpamFilter;

    /// <summary>In the log, because a message that never came is looked for there.</summary>
    private static string Describe(MailProtectionPatch patch) => string.Join(", ", new[]
    {
        patch.Strictness is { } strictness ? $"filter {strictness}" : null,
        patch.HeldBackMail is { } often ? $"notices {often}" : null,
        patch.HeldBackKinds is { } kinds ? $"notices about {kinds}" : null,
        patch.EncryptedArrival is { } arrival ? $"encrypted arrival {(arrival ? "on" : "off")}" : null,
        patch.EncryptedSending is { } sending ? $"encrypted sending {(sending ? "on" : "off")}" : null,
        patch.Sender is { } sender ? $"{sender.IsTrusted switch { true => "trusts", false => "refuses", _ => "forgets" }} {sender.Pattern.Trim()}" : null
    }.OfType<string>());

    private async Task<MailProtection> ReadAsync(string grantId, CancellationToken cancellationToken) =>
        await OwnMailbox.AskAsync(() => broker.FindProtectionAsync(grantId, cancellationToken)) ?? throw new RequestRefusedException(ProblemCodes.AccessEnded);
}
