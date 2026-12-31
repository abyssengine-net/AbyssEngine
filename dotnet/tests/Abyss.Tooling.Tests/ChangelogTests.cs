using System.Globalization;
using System.Text.RegularExpressions;

namespace Abyss.Tooling.Tests;

/// <summary>
/// CHANGELOG.md, which tools/release-editor.cs sends to the website as a version's notes, which the website and the Hub
/// show: a Stable or LTS version's own section, or Unreleased for an Alpha or Beta version, which has none. Unreleased
/// comes first, released sections newest first, and each change is one short line.
/// </summary>
public sealed partial class ChangelogTests
{
    /// <summary>The longest a change's line may be, its "- " included: one line in the Hub's notes window.</summary>
    private const int LongestLine = 120;

    /// <summary>The kinds a section groups its changes under, in the order they come.</summary>
    private static readonly string[] Kinds = ["Breaking", "New", "Changed", "Faster", "Fixed"];

    /// <summary>A Stable or LTS release renames Unreleased to its version and starts a new one above it, ready for the next change.</summary>
    [Fact]
    public void UnreleasedComesFirst()
    {
        List<Section> sections = Sections();

        Assert.True(sections.Count > 0 && sections[0].Title == "Unreleased", "The first section of CHANGELOG.md is ## Unreleased.");
    }

    /// <summary>Each released section names its version and date, newest first, and says at least one change.</summary>
    [Fact]
    public void ReleasedSectionsAreNewestFirst()
    {
        List<string> wrong = [];
        Version? newer = null;
        foreach (Section section in Sections().Skip(1))
        {
            if (section.Version is null || !System.Version.TryParse(section.Version, out Version? version))
            {
                wrong.Add($"line {section.Line}: \"## {section.Title}\" is not \"## <version> - <yyyy-mm-dd>\"");
                continue;
            }

            if (newer is not null && version >= newer)
            {
                wrong.Add($"line {section.Line}: {version} comes after {newer}, which is not newer");
            }

            if (!section.Lines.Exists(line => line.Text.StartsWith("- ", StringComparison.Ordinal)))
            {
                wrong.Add($"line {section.Line}: {version} says no change");
            }

            newer = version;
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    /// <summary>
    /// What changed, in a line, as a commit title says it: an explanation is the commit's body, never the changelog.
    /// Kinds come in one order, so every version reads the same way.
    /// </summary>
    [Fact]
    public void EachChangeIsOneShortLine()
    {
        List<string> wrong = [];
        foreach (Section section in Sections())
        {
            int kind = -1;
            bool changes = true;
            foreach ((int number, string text) in section.Lines)
            {
                if (text.Length == 0)
                {
                    continue;
                }

                if (text.StartsWith("### ", StringComparison.Ordinal))
                {
                    int next = Array.IndexOf(Kinds, text[4..]);
                    if (next < 0)
                    {
                        wrong.Add($"line {number}: \"{text}\" is none of {string.Join(", ", Kinds)}");
                    }
                    else if (next <= kind)
                    {
                        wrong.Add($"line {number}: {Kinds[next]} comes before {Kinds[kind]}, or twice");
                    }
                    else if (!changes)
                    {
                        wrong.Add($"line {number}: {Kinds[kind]} above it lists no change");
                    }

                    kind = Math.Max(kind, next);
                    changes = false;
                }
                else if (!text.StartsWith("- ", StringComparison.Ordinal))
                {
                    wrong.Add($"line {number}: \"{Short(text)}\" is not a change: one line, \"- \" first, and no paragraph");
                }
                else if (kind < 0)
                {
                    wrong.Add($"line {number}: a change under no kind ({string.Join(", ", Kinds)})");
                }
                else
                {
                    changes = true;
                    if (text.Length > LongestLine)
                    {
                        wrong.Add($"line {number}: {text.Length} characters, past {LongestLine}: say it shorter");
                    }

                    if (text.EndsWith('.'))
                    {
                        wrong.Add($"line {number}: ends with a period, as no title does");
                    }
                }
            }

            if (!changes)
            {
                wrong.Add($"line {section.Line}: {section.Title}'s last kind, {Kinds[kind]}, lists no change");
            }
        }

        Assert.True(wrong.Count == 0, "CHANGELOG.md:\n" + string.Join('\n', wrong));
    }

    /// <summary>
    /// The release tool knows each channel the Release editor workflow offers, and no other: one it did not know would
    /// be refused, and Stable and LTS are told apart from the rest by name.
    /// </summary>
    [Fact]
    public void TheReleaseToolKnowsTheWorkflowsChannels()
    {
        string tool = File.ReadAllText(Path.Combine(Repository(), "tools", "release-editor.cs"));
        string workflow = File.ReadAllText(Path.Combine(Repository(), ".github", "workflows", "release-editor.yml"));

        Match known = Regex.Match(tool, @"string\[\] channels = \[(?<names>[^\]]*)\];");
        Match offered = Regex.Match(workflow, @"options: \[(?<names>[^\]]*)\]");
        Assert.True(known.Success, "tools/release-editor.cs names its channels");
        Assert.True(offered.Success, "release-editor.yml offers its channels");
        Assert.Equal(Names(offered), Names(known));
        Assert.Contains("bool lasting = channel is \"Stable\" or \"LongTermSupport\";", tool, StringComparison.Ordinal);

        static string[] Names(Match list) => [.. list.Groups["names"].Value.Split(',').Select(name => name.Trim().Trim('"'))];
    }

    private static string Short(string text) => text.Length > 60 ? text[..60] + "..." : text;

    /// <summary>The file's sections, each from its "## " heading to the next; what comes before the first is its title.</summary>
    private static List<Section> Sections()
    {
        string[] lines = File.ReadAllText(Path.Combine(Repository(), "CHANGELOG.md")).ReplaceLineEndings("\n").Split('\n');
        List<Section> sections = [];
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Match released = Released().Match(line);
                string? version = released.Success
                    && DateOnly.TryParseExact(released.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                    ? released.Groups["version"].Value
                    : null;
                sections.Add(new Section(line[3..], version, i + 1, []));
            }
            else if (sections.Count > 0)
            {
                sections[^1].Lines.Add((i + 1, line));
            }
        }

        return sections;
    }

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("No repository above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"^## (?<version>\d+\.\d+\.\d+) - (?<date>\d{4}-\d{2}-\d{2})$")]
    private static partial Regex Released();

    /// <param name="Title">What follows "## ".</param>
    /// <param name="Version">The version a released section is of, where its title is "version - date".</param>
    /// <param name="Line">The heading's line number, from 1.</param>
    /// <param name="Lines">The lines under the heading, each with its number.</param>
    private sealed record Section(string Title, string? Version, int Line, List<(int Number, string Text)> Lines);
}
