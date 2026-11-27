using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The editor's own program, as .NET made it, bound to its assembly where a Mac's app keeps it.</summary>
public sealed class EditorProgramTests
{
    /// <summary>
    /// The program the editor's build made is bound to its assembly once, with room after for the path
    /// to the assembly in the app's <c>Contents/Resources</c>; bound there and back it is the same program.
    /// </summary>
    [Fact]
    public void TheEditorsProgramIsBoundToItsAssemblyInTheApp()
    {
        string program = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? EditorBundle.Program + ".exe" : EditorBundle.Program);
        byte[] made = File.ReadAllBytes(program);

        byte[] bound = EditorBundle.Rebound(made, EditorBundle.Program + ".dll", EditorBundle.BoundTo);

        Assert.NotEqual(made, bound);
        Assert.Equal(made, EditorBundle.Rebound(bound, EditorBundle.BoundTo, EditorBundle.Program + ".dll"));
    }
}
