namespace Cowlook.Core.Rules;

/// <summary>An address mail is currently redirected to, for the audit log and for banners.</summary>
public sealed record RedirectTarget(string Address, RedirectSource Source, RuleId? RuleId = null);
