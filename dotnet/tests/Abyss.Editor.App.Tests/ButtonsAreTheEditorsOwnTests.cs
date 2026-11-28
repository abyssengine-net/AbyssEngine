using System.Text.RegularExpressions;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The editor's source is held to the one way it makes a button, so that what a button shows is in
/// its middle wherever a new one is added: no button of the library's own, no square selectable that
/// is an icon alone, and no icon put where it is drawn by its advance rather than its picture. And to
/// the one way a row is highlighted: no selectable, menu item, menu or tree node of the library's
/// own, whose highlight is square, where the editor's has a frame's corners.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the source, and not the screen.</b> A button the library draws is not one the editor can
/// find on the screen to measure, and the mistake comes back each time a new icon button is
/// written: Dear ImGui puts a label too wide for the room its padding leaves at the room's left, so
/// an icon in a square button sat three pixels right of its middle - the hierarchy's +, the Logs
/// panel's buttons, the Audio tab's timer, each found by the person and fixed one at a time. Each
/// way that is wrong is a way of writing it, which is refused here; how
/// <c>Abyss.Editor.Gui.Buttons</c> centers each is held by the Gui tests.
/// </para>
/// <para>
/// A line that must do one of these on purpose says why on the line before, with
/// <c>// Left on purpose:</c>.
/// </para>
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
