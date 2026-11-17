using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Every tooltip in the editor goes through <c>Abyss.Editor.Gui.Tooltips</c>, which keeps it inside
/// the window it belongs to.
/// </summary>
/// <remarks>
/// A tooltip left to the library at the editor's right-hand edge is given a window of its own. The
/// first fix routed the new ones through <c>Tooltips</c> and left a rotation box's alone, and a
/// person found that one stretched across a window at the edge of a narrower editor. So this reads
/// the editor's source, which is the only place the mistake can be seen before somebody hovers.
/// </remarks>
public sealed partial class TooltipTests
{
    [GeneratedRegex(@"ImGui\.(SetTooltip|SetItemTooltip|BeginItemTooltip|BeginTooltip)\s*\(")]
    private static partial Regex LibraryTooltip();

    private static string EditorSource([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Abyss.Editor.App"));

    /// <summary>Nothing in the editor asks the library for a tooltip itself.</summary>
    [Fact]
    public void NoTooltipIsLeftToTheLibrary()
    {
        string folder = EditorSource();
        string[] files = Directory.GetFiles(folder, "*.cs", SearchOption.TopDirectoryOnly);
        Assert.Contains(files, file => Path.GetFileName(file) == "Panels.cs");

        List<string> found = [];
        foreach (string file in files)
        {
            string[] lines = File.ReadAllLines(file);
            for (int at = 0; at < lines.Length; at++)
            {
                if (LibraryTooltip().IsMatch(lines[at]))
                {
                    found.Add($"{Path.GetFileName(file)}:{at + 1}: {lines[at].Trim()}");
                }
            }
        }

        Assert.Empty(found);
    }
}
