namespace Cowlook.Core.Rules;

/// <summary>Who owns the filter of a mailbox at the moment.</summary>
public enum FilterState
{
    /// <summary>No script is active and cowlook has none. The first change creates and activates it.</summary>
    Empty,

    /// <summary>Another program's script is active. Changes need <see cref="IRuleProvider.ActivateAsync"/> first.</summary>
    ForeignActive,

    /// <summary>cowlook's script is active and is what cowlook wrote.</summary>
    Managed,

    /// <summary>cowlook has a script, but another one or none is active.</summary>
    ManagedInactive,

    /// <summary>cowlook's script is active, but another program changed it. Only restoring is possible.</summary>
    ModifiedExternally
}
