using Cowlook.Server.Services.Operations;

namespace Cowlook.Integration.Tests;

/// <summary>A disk with as much room as a test wants. The real one of the machine must not decide a test.</summary>
internal sealed class FakeDisk : IDiskSpace
{
    public long FreeBytes { get; set; } = 1L << 40;

    public long GetFreeBytes(string directory) => FreeBytes;
}
