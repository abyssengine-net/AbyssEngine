using System.Text.RegularExpressions;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Holds the editor's source to its one way of making a button, so a new button's content is
/// centered: no library button, no icon-only square selectable, and no icon placed by its advance
/// instead of its picture. And to its one way of highlighting a row: no library selectable, menu
/// item, menu or tree node, whose highlight is square, where the editor's has rounded corners. And to
/// its one way of dragging a number: no library drag, whose pointer stops at the window's edge where
/// the editor's comes back at the opposite one. And to its one way of beginning a dialog, in a window of
/// its own, where the library's is drawn in the window it was opened from and a torn-off panel can cover it.
/// </summary>
/// <remarks>
/// It checks the source, not the screen, because a library-drawn button cannot be found on screen to
/// measure, and the mistake recurs with each new icon button: Dear ImGui left-aligns a label too wide
/// for its padded space, putting an icon in a square button three pixels right of center. Each wrong
/// way of writing it is refused here; the Gui tests check how <c>Abyss.Editor.Gui.Buttons</c> centers
/// each. A line that must do one of these on purpose says why on the line before, with
/// <c>// Left on purpose:</c>.
/// </remarks>
public sealed partial class ButtonsAreTheEditorsOwnTests
{
    /// <summary>The library's own buttons, which put a label too wide for their padding at its left.</summary>
    [GeneratedRegex(@"\bImGui\.(Button|SmallButton)\(")]
    private static partial Regex LibraryButton();

    /// <summary>A selectable whose label is an icon alone, which the library puts at its left.</summary>
    [GeneratedRegex(@"\b(ImGui|Buttons)\.Selectable\(\s*(\$""\{Icons\.\w+\}(##[^""]*)?""|Icons\.\w+\s*(\+\s*""##[^""]*""\s*)?[,)])")]
    private static partial Regex IconSelectable();

    /// <summary>A row of the library's own, whose highlight is square.</summary>
    [GeneratedRegex(@"\bImGui\.(Selectable|MenuItem|BeginMenu|TreeNode|TreeNodeEx)\(")]
    private static partial Regex SquareHighlight();

    /// <summary>An icon centered by its advance, which is wider than the box Phosphor draws it in the middle of.</summary>
    [GeneratedRegex(@"CalcTextSize\(Icons\.\w+\)[^;]*/\s*2|AddText\([^;]*/\s*2f?[^;]*,\s*Icons\.\w+\)")]
    private static partial Regex IconByAdvance();

    /// <summary>Escape heard straight from the library, past a menu or list open on top that it closes first.</summary>
    [GeneratedRegex(@"\bImGui\.IsKey(Pressed|Down|Released)\(ImGuiKey\.Escape\b")]
    private static partial Regex EscapePastPopups();

    /// <summary>A number drag of the library's own, whose pointer stops at the window's edge.</summary>
    [GeneratedRegex(@"\bImGui\.Drag(Float|Int|Scalar)\w*\(")]
    private static partial Regex LibraryDrag();

    /// <summary>A dialog of the library's own, drawn in whichever window it was opened from, where a torn-off panel can cover it.</summary>
    [GeneratedRegex(@"\b(ImGui\.BeginPopupModal|ImGuiNative\.igBeginPopupModal)\(")]
    private static partial Regex LibraryDialog();

    /// <summary>
    /// No source of the editor's makes a button with the library itself, but the one place that is
    /// the editor's way of making one; no selectable is an icon alone; no icon is centered by its
    /// advance; and nothing reads Escape past the popup on top - each found says where, and how to
    /// write it instead.
    /// </summary>
    [Fact]
    public void EveryButtonGoesThroughTheEditorsOwn()
    {
        var found = new List<string>();
        foreach (string file in Sources())
        {
            string[] lines = File.ReadAllLines(file);
            string name = Path.GetFileName(file);
            for (int at = 0; at < lines.Length; at++)
            {
                string line = lines[at];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                    || (at > 0 && lines[at - 1].Contains("// Left on purpose:", StringComparison.Ordinal)))
                {
                    continue;
                }

                if (name != "Buttons.cs" && LibraryButton().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: a button of the library's own, whose label is drawn right of its middle where the button is narrow; use Buttons.Text, Buttons.Small or Buttons.Icon");
                }

                if (name != "Buttons.cs" && IconSelectable().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: a selectable that is an icon alone, drawn at its left; use Buttons.IconSelectable");
                }

                if (name != "Buttons.cs" && SquareHighlight().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: a row of the library's own, its highlight square; use Buttons.Selectable, Buttons.MenuItem, Buttons.BeginMenu or Buttons.TreeNode");
                }

                if (name != "Popups.cs" && EscapePastPopups().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: Escape read past the popup on top, which it closes first; use Popups.Escaped");
                }

                if (name != "Drags.cs" && LibraryDrag().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: a number drag of the library's own, whose pointer stops at the window's edge; use Drags.Float, Drags.Int or Drags.Scalar, which wrap it");
                }

                if (name != "Dialogs.cs" && LibraryDialog().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: a dialog of the library's own, in the window it was opened from, which a torn-off panel can cover; use Dialogs.Begin, which gives it a window of its own above the rest");
                }

                if (IconByAdvance().IsMatch(line))
                {
                    found.Add($"{name}:{at + 1}: an icon centered by its advance; use GuiRuntime.DrawTextIcon, which centers its picture");
                }
            }
        }

        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    /// <summary>The rules find what they are for, so a rule that matched nothing would say so.</summary>
    [Theory]
    [InlineData("if (ImGui.Button($\"{Icons.Plus}##add\", new Vector2(button, button)))", true, false, false, false)]
    [InlineData("bool pressed = ImGui.Button(letter, size);", true, false, false, false)]
    [InlineData("if (ImGui.SmallButton(name))", true, false, false, false)]
    [InlineData("Buttons.Selectable($\"{Icons.DotsSixVertical}##grip\", false, ImGuiSelectableFlags.None, size);", false, true, false, false)]
    [InlineData("if (ImGui.Selectable(Icons.DotsSixVertical + \"##row\", picked))", false, true, true, false)]
    [InlineData("draw.AddText(center - (ImGui.CalcTextSize(Icons.Lightning) / 2f), amber, Icons.Lightning);", false, false, false, true)]
    [InlineData("draw.AddText((min + max - glyph) / 2f, blue, Icons.FlagPennant);", false, false, false, true)]
    [InlineData("if (Buttons.Text($\"{Icons.Plus}##add\", size))", false, false, false, false)]
    [InlineData("Buttons.Selectable($\"{Icons.File} {name}\", picked);", false, false, false, false)]
    [InlineData("ImGui.Selectable($\"{Icons.File} {name}\", picked);", false, false, true, false)]
    [InlineData("if (ImGui.MenuItem(\"Save\", \"Ctrl+S\"))", false, false, true, false)]
    [InlineData("bool open = ImGui.BeginMenu(\"File\");", false, false, true, false)]
    [InlineData("bool open = ImGui.TreeNodeEx(label, flags);", false, false, true, false)]
    [InlineData("if (Buttons.MenuItem(\"Save\", \"Ctrl+S\"))", false, false, false, false)]
    [InlineData("float lead = held ? ImGui.CalcTextSize(Icons.Check).X : Ring;", false, false, false, false)]
    public void TheRulesFindWhatTheyAreFor(string line, bool library, bool selectable, bool square, bool byAdvance)
    {
        Assert.Equal(
            (library, selectable, square, byAdvance),
            (LibraryButton().IsMatch(line), IconSelectable().IsMatch(line), SquareHighlight().IsMatch(line), IconByAdvance().IsMatch(line)));
    }

    /// <summary>The rule for number drags finds the library's, and not the editor's own.</summary>
    [Theory]
    [InlineData("if (ImGui.DragFloat(\"##x\", ref x, 0.1f))", true)]
    [InlineData("changed |= ImGui.DragInt2(\"##size\", ref size[0]);", true)]
    [InlineData("if (ImGui.DragScalar(id, ImGuiDataType.Double, (IntPtr)(&value)))", true)]
    [InlineData("if (Drags.Float(\"##x\", ref x, 0.1f))", false)]
    [InlineData("if (Drags.Scalar(id, ImGuiDataType.Double, (IntPtr)(&value)))", false)]
    public void TheDragRuleFindsTheLibrarysDrags(string line, bool library) =>
        Assert.Equal(library, LibraryDrag().IsMatch(line));

    /// <summary>The rule for dialogs finds the library's, and not the editor's own or the library's other popups.</summary>
    [Theory]
    [InlineData("if (!ImGui.BeginPopupModal(SaveTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize))", true)]
    [InlineData("begun = ImGuiNative.igBeginPopupModal(title, null, flags) != 0;", true)]
    [InlineData("if (!Dialogs.Begin(SaveTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize))", false)]
    [InlineData("if (ImGui.BeginPopup(\"##menu\"))", false)]
    public void TheDialogRuleFindsTheLibrarysDialogs(string line, bool library) =>
        Assert.Equal(library, LibraryDialog().IsMatch(line));

    /// <summary>Every C# file of the editor's application and of its interface's library.</summary>
    private static IEnumerable<string> Sources()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                string source = Path.Combine(folder.FullName, "dotnet", "src");
                string[] files =
                [
                    .. Directory.EnumerateFiles(Path.Combine(source, "Abyss.Editor.App"), "*.cs", SearchOption.TopDirectoryOnly),
                    .. Directory.EnumerateFiles(Path.Combine(source, "Abyss.Editor.Gui"), "*.cs", SearchOption.TopDirectoryOnly),
                ];
                Assert.True(files.Length > 10, "the editor's sources were not found");
                return files;
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }
}
