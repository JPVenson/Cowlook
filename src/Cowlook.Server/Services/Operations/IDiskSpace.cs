namespace Cowlook.Server.Services.Operations;

/// <summary>Tells how much room is left. Tests put another one in its place.</summary>
internal interface IDiskSpace
{
    /// <exception cref="IOException">The disk does not answer.</exception>
    long GetFreeBytes(string directory);
}
