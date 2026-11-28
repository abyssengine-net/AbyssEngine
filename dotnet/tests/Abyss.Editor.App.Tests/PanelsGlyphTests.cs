using System.Globalization;
using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>Every character the editor's text says is one its fonts draw.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A string or a character written in the code, with what is between its quotes.</summary>
    [GeneratedRegex("""(?:"(?<text>(?:[^"\\\r\n]|\\.)*)")|(?:'(?<text>(?:[^'\\\r\n]|\\.){1,6})')""")]
    private static partial Regex Quoted();

    /// <summary>A character written as its number: <c>→</c>.</summary>
    [GeneratedRegex(@"\\u(?<hex>[0-9A-Fa-f]{4})")]
    private static partial Regex Escaped();

    /// <summary>
    /// Every character beyond ASCII that the editor's panels and view models write in their text -
    /// a string or a character in their code, written as itself or as its number, not in a comment -
    /// has a glyph in the atlas the editor draws with: Roboto's, or one of the icons merged into it.
    /// </summary>
    /// <remarks>
    /// A character outside the atlas - <c>→</c>, say, which Roboto has no glyph for - is drawn as the
    /// fallback glyph, which reads as a bug in the text rather than as a missing glyph, so it is
    /// looked for here rather than on a screen.
    /// </remarks>
    [Fact]
    public void EveryCharacterTheEditorWritesIsInItsFonts()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        Settle(gui, new Panels(Editor()));
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        string source = Path.Combine(Repository(), "dotnet", "src");
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(source, "Abyss.Editor.App"), "*.cs")
            .Concat(Directory.EnumerateFiles(Path.Combine(source, "Abyss.Editor.ViewModels"), "*.cs")))
        {
            int line = 0;
            foreach (string text in File.ReadLines(file))
            {
                line++;
                if (text.TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (Match quoted in Quoted().Matches(text))
                {
                    string written = Escaped().Replace(quoted.Groups["text"].Value, number => ((char)int.Parse(number.Groups["hex"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());
                    foreach (char character in written.Where(each => each > 0x7F && !char.IsSurrogate(each)))
                    {
                        if (AtlasGlyph.Of(face, character) is null)
                        {
                            missing.Add($"U+{(int)character:X4} '{character}' in {Path.GetFileName(file)}:{line}");
                        }
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, $"No glyph for: {string.Join("; ", missing)}");
    }

    /// <summary>The repository the tests were built from.</summary>
    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }
}
