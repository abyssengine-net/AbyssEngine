using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Physics3D;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// The Jolt calls the package makes without .NET's GC transition are the reads listed here, no more
/// and no fewer: each was read in the shim (<c>abyss_jolt.cpp</c>) as one that is short, takes no lock,
/// makes nothing and calls nothing back. One given the attribute and not listed was not read so, and
/// one listed that lost it pays the transition again.
/// </summary>
public sealed class TransitionTests
{
    private static readonly string[] Read =
    [
        "abyss_jolt_joint_read",
        "abyss_jolt_mesh_worked_out",
    ];

    [Fact]
    public void OnlyJoltsShortReadsSkipTheTransition()
    {
        string[] suppressed =
        [
            .. typeof(Jolt)
                .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.GetCustomAttribute<SuppressGCTransitionAttribute>() is not null)
                .Select(method => method.GetCustomAttribute<LibraryImportAttribute>()?.EntryPoint ?? method.Name)
                .Order(StringComparer.Ordinal),
        ];

        Assert.Equal(Read, suppressed);
    }
}
