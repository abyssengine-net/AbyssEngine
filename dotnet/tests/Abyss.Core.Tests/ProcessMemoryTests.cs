namespace Abyss.Core.Tests;

/// <summary>The process's memory as the Profiler shows it.</summary>
public sealed class ProcessMemoryTests
{
    /// <summary>
    /// The footprint an iOS game's Profiler shows, where .NET's working set is 0, read from mach as it is on any Apple
    /// platform: more than nothing, and grown by about as much as the process writes to memory it had not touched.
    /// </summary>
    [Fact]
    public void AnApplePlatformsFootprintOfTheProcessIsReadFromMach()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        const int Written = 64 << 20;
        long before = ProcessMemory.Footprint();
        byte[] held = new byte[Written];
        Array.Fill(held, (byte)1);
        long after = ProcessMemory.Footprint();
        GC.KeepAlive(held);

        Assert.True(before > 0, $"{before}");
        Assert.True(after - before >= Written * 3L / 4, $"{before} then {after}");
    }
}
