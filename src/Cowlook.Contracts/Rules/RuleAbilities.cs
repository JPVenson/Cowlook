namespace Cowlook.Contracts;

/// <summary>What rules of this account can do. The mail server decides, and the operator about redirects.</summary>
/// <param name="Conditions">Usable constants of <see cref="RuleConditionTypes"/>. Empty while the mail server has not been asked.</param>
/// <param name="Actions">Usable constants of <see cref="RuleActionTypes"/>.</param>
/// <param name="AttachmentsAreGuessed">"Has attachment" goes by the headers of the parts and can be wrong.</param>
/// <param name="AllowedRedirectDomains">Domains mail may be sent on to besides those of the account, or null for every domain.</param>
public sealed record RuleAbilities(
    IReadOnlyList<string> Conditions,
    IReadOnlyList<string> Actions,
    bool AttachmentsAreGuessed,
    bool PreviousScript,
    int MaxRules,
    int MaxRecipients,
    IReadOnlyList<string>? AllowedRedirectDomains);
