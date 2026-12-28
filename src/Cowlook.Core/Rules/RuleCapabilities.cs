using System.Collections.Frozen;

namespace Cowlook.Core.Rules;

/// <summary>What rules of an account can do. Computed from what the mail server announces.</summary>
public sealed record RuleCapabilities
{
    public static RuleCapabilities None { get; } = new()
    {
        Conditions = FrozenSet<string>.Empty,
        Actions = FrozenSet<string>.Empty
    };

    public bool IsSupported { get; init; }

    /// <summary>Usable ids of <see cref="RuleConditionKinds"/>.</summary>
    public required IReadOnlySet<string> Conditions { get; init; }

    /// <summary>Usable ids of <see cref="RuleActionKinds"/>.</summary>
    public required IReadOnlySet<string> Actions { get; init; }

    /// <summary>"Has attachment" goes by the headers of the parts and can be wrong.</summary>
    public bool AttachmentsAreGuessed { get; init; }

    /// <summary>A script that was active before can keep running.</summary>
    public bool PreviousScript { get; init; }

    /// <summary>Redirects one message can trigger, or null when the server does not say.</summary>
    public int? MaxRedirects { get; init; }

    public int MaxRecipientsPerRule => Math.Min(FilterLimits.MaxRecipients, MaxRedirects ?? FilterLimits.MaxRecipients);
}
