namespace Abyss.Physics2D.Tests;

/// <summary>Box2D's library, built as the package carries it to players.</summary>
public sealed class Box2DLibraryTests
{
    /// <summary>
    /// On Windows it loads with nothing but Windows' own libraries: a player who never installed the Visual C++
    /// redistributable has no vcruntime140.dll, and the game's 2D physics would never start.
    /// </summary>
    [Fact]
    public void OnWindowsItNeedsNoVisualCppRuntime()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string library = Path.Combine(AppContext.BaseDirectory, "box2d.dll");
        Assert.Contains("KERNEL32.dll", WindowsImports.Of(library), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(WindowsImports.FromVisualCppRuntime(library));
    }
}
