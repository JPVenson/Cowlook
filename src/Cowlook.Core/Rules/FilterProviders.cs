namespace Cowlook.Core.Rules;

/// <summary>What an account offers for filters. Both may work on the same script and then share its revision.</summary>
public sealed record FilterProviders(IRuleProvider Rules, IMailboxSettingsProvider MailboxSettings);
