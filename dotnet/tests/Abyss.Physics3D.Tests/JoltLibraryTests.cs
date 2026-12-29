using Abyss.Physics2D.Tests;

namespace Abyss.Physics3D.Tests;

/// <summary>Jolt's library, built as the package carries it to players.</summary>
public sealed class JoltLibraryTests
{
    /// <summary>
    /// On Windows it loads with nothing but Windows' own libraries: a player who never installed the Visual C++
    /// redistributable has no vcruntime140.dll or msvcp140.dll, and the game's 3D physics would never start.
    /// </summary>
    [Fact]
    public void OnWindowsItNeedsNoVisualCppRuntime()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string library = Path.Combine(AppContext.BaseDirectory, "jolt.dll");
        Assert.Contains("KERNEL32.dll", WindowsImports.Of(library), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(WindowsImports.FromVisualCppRuntime(library));
    }
}
