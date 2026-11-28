using System.Text.RegularExpressions;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The editor draws text as it is: none of Dear ImGui's calls that read their text as a format -
/// a % in a name, a path or a note taken for a directive, "about 8% slower" drawn as
/// "about 8(null)lower", and a name with %n in it able to stop the editor - but in the two
/// helpers that draw it safely, <c>Panels.Said</c> and <c>Panels.SaidWrapped</c>.
/// </summary>
public sealed partial class TextAsItIsTests
{
    /// <summary>Every C# file of the editor's own read for a call that formats its text, each found named with its line.</summary>
    [Fact]
    public void NoTextIsDrawnAsAFormat()
    {
        string source = Path.Combine(Repository(), "dotnet", "src");
        List<string> found = [];
        foreach (string project in (string[])["Abyss.Editor.App", "Abyss.Editor.Gui"])
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(source, project), "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
            {
                string[] lines = File.ReadAllLines(file);
                for (int at = 0; at < lines.Length; at++)
                {
                    if (Formatting().IsMatch(lines[at]) && !lines[at].Contains("internal static void SaidWrapped", StringComparison.Ordinal))
                    {
                        found.Add($"{Path.GetFileName(file)}:{at + 1}: {lines[at].Trim()}");
                    }
                }
            }
        }

        Assert.Empty(found);
    }

    /// <summary>Dear ImGui's calls that read their text as a format, as the binding names them.</summary>
    [GeneratedRegex(@"ImGui\.(Text|TextDisabled|TextColored|TextWrapped|BulletText|LabelText|SetTooltip|SetItemTooltip)\(")]
    private static partial Regex Formatting();

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("the repository was not found above " + AppContext.BaseDirectory);
    }
}
