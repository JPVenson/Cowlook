namespace Cowlook.Server.Services.Operations;

internal sealed class DiskSpace : IDiskSpace
{
    // Works for every directory, not only for the root of a file system.
    public long GetFreeBytes(string directory) => new DriveInfo(directory).AvailableFreeSpace;
}
