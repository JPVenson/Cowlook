namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>States of a grant (plan/00-r1-core, section 8.2).</summary>
internal enum GrantState
{
    /// <summary>The entry is being added at mailcow. After a restart nobody has its password.</summary>
    Creating,

    Current,

    /// <summary>Switched off at mailcow by its owner. cowlook never deletes such an entry.</summary>
    Suspended,

    /// <summary>To be deleted at mailcow, repeated until confirmed.</summary>
    Removing,

    /// <summary>Gone at mailcow. Kept only until the server has learned the reason.</summary>
    Ended
}
