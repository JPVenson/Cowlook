namespace Cowlook.Core.Calendar;

/// <summary>How the zone of a value was found.</summary>
public enum ZoneSource
{
    None,
    Tzdb,
    WindowsName,
    EmbeddedDefinition,

    /// <summary>The zone is unknown. An offset read from its name is used, or UTC. The user sees a warning.</summary>
    FixedOffsetFallback
}
