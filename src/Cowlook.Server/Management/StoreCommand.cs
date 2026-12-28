namespace Cowlook.Server.Management;

/// <summary>A verb that works at the database while no server runs.</summary>
internal enum StoreCommand
{
    Migrate,

    /// <summary>Tells the version of the schema and changes nothing.</summary>
    ShowSchema,
    FinalizeRestore
}
