namespace Cowlook.Core.Rules;

/// <summary>Automatic replies and forwarding of one account. All failures are <see cref="FilterException"/>.</summary>
public interface IMailboxSettingsProvider
{
    /// <summary>As of the last answer of the server. Nothing is supported before the first one.</summary>
    MailboxSettingsCapabilities Capabilities { get; }

    Task<FilterSnapshot> ApplyAsync(MailboxSettingsChange change, string expectedRevision, FilterContext context, CancellationToken cancellationToken);
}
