using Abyss.Physics2D.Tests;

namespace Abyss.Navigation.Tests;

/// <summary>Recast's library, built as the package carries it to players.</summary>
public sealed class RecastLibraryTests
{
    /// <summary>
    /// On Windows it loads with nothing but Windows' own libraries: a player who never installed the Visual C++
    /// redistributable has no vcruntime140.dll or msvcp140.dll, and the game's navigation would never start.
    /// </summary>
    [Fact]
    public void OnWindowsItNeedsNoVisualCppRuntime()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string library = Path.Combine(AppContext.BaseDirectory, "recast.dll");
        Assert.Contains("KERNEL32.dll", WindowsImports.Of(library), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(WindowsImports.FromVisualCppRuntime(library));
    }
}
