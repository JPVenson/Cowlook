namespace Cowlook.Core.Rules;

public enum RestoreKind
{
    /// <summary>Repairs a script another program changed. Takes its model block, else the stored copy, else starts empty.</summary>
    LastVersion,

    /// <summary>Returns to the version before the last write.</summary>
    PreviousVersion
}
