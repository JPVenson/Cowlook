using Cowlook.Core.Configuration;
using Cowlook.Server.Services.Operations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Tests;

public sealed class StorageGuardTests
{
    private const long GiB = 1L << 30;

    [Fact]
    public void The_level_follows_the_free_space_and_does_not_flutter_at_a_limit()
    {
        var disk = new Disk();
        using var guard = new StorageGuard(new("/data", "", new("", ""), 20 * GiB, MinFreeSpace: 10 * GiB), disk, TimeProvider.System, NullLogger<StorageGuard>.Instance);
        (double Free, string Level)[] course =
        [
            (50, "Normal"), (10, "Normal"), (9.9, "Low"), (10.5, "Low"), (11, "Normal"), (10.1, "Normal"), (5, "Low"), (4.9, "Critical"), (5.4, "Critical"), (5.5, "Low"),
            (1, "Critical"), (12, "Normal")
        ];
        foreach (var (free, level) in course)
        {
            disk.Free = (long)(free * GiB);
            Assert.Equal((free, level), (free, guard.Check().ToString()));
        }

        // The smallest of the disks counts, and one that does not answer changes nothing.
        disk.FreeOfRoot = GiB;
        Assert.Equal(StorageLevel.Critical, guard.Check());
        Assert.Equal(10 * GiB, guard.MissingBytes);
        disk.IsBroken = true;
        Assert.Equal(StorageLevel.Critical, guard.Check());
    }

    private sealed class Disk : IDiskSpace
    {
        public long Free { get; set; }
        public long FreeOfRoot { get; set; } = long.MaxValue;
        public bool IsBroken { get; set; }

        public long GetFreeBytes(string directory) => IsBroken ? throw new IOException("broken") : directory == "/" ? FreeOfRoot : Free;
    }
}
