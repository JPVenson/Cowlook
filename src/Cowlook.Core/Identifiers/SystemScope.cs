namespace Cowlook.Core.Identifiers;

/// <summary>
/// The scope of work nobody is signed in for, such as synchronisation. It names one account. Other accounts of
/// the same principal stay invisible.
/// </summary>
public readonly record struct SystemScope(AccountScope Account);
