using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's skills for AI coding agents: the repository's skills folder, carried by the editor,
/// each a skill as the Agent Skills format has one, its manual links to pages the manual has; and
/// written into a game where its agents look, kept as the engine's while the game's own are left alone.
/// </summary>
public sealed partial class AgentSkillsTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), $"abyss-agent-skills-{Guid.NewGuid():N}");

    public AgentSkillsTests() => Directory.CreateDirectory(_home);

    public void Dispose() => Directory.Delete(_home, recursive: true);

    /// <summary>
    /// The editor carries every file of the repository's skills but its README, as written, and each
    /// skill has a SKILL.md opening with its name, the folder's, as the format names one, and what it is
    /// for, short enough for the format.
    /// </summary>
    [Fact]
    public void TheEditorCarriesTheRepositorysSkills_EachAsTheFormatHasOne()
    {
        string skills = Path.Combine(Repository(), "skills");
        Dictionary<string, string> written = Directory.EnumerateFiles(skills, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetDirectoryName(file) != skills)
            .ToDictionary(file => Path.GetRelativePath(skills, file).Replace('\\', '/'), file => File.ReadAllText(file).ReplaceLineEndings("\n"), StringComparer.Ordinal);
        Assert.Equal(written.Keys.Order(StringComparer.Ordinal), AgentSkills.Files.Keys.Order(StringComparer.Ordinal));
        Assert.All(written, file => Assert.Equal(file.Value, AgentSkills.Files[file.Key]));

        Assert.Equal(
            ["abyss-building-games", "abyss-components-and-systems", "abyss-editing-scenes", "abyss-scenes-prefabs-assets", "abyss-ui-and-input"],
            AgentSkills.Names);
        foreach (string name in AgentSkills.Names)
        {
            Match front = FrontMatter().Match(AgentSkills.Files[$"{name}/SKILL.md"]);
            Assert.True(front.Success, name);
            Assert.Equal(name, front.Groups["name"].Value);
            Assert.Matches("^abyss-[a-z0-9]+(-[a-z0-9]+)*$", name);
            Assert.InRange(name.Length, 1, 64);
            string description = front.Groups["description"].Value.Trim().Trim('"');
            Assert.InRange(description.Length, 1, 1024);
        }
    }

    /// <summary>Every page of the manual a skill links to is one the manual has.</summary>
    [Fact]
    public void ASkillsManualLinksAreThePagesTheManualHas()
    {
        string manual = Path.Combine(Repository(), "docs", "manual");
        string[] links = [.. AgentSkills.Files.Values.SelectMany(text => ManualLink().Matches(text).Select(link => link.Groups["page"].Value)).Distinct(StringComparer.Ordinal)];
        Assert.NotEmpty(links);
        Assert.All(links, page => Assert.True(File.Exists(Path.Combine(manual, page + ".md")), $"The manual has no page {page}."));
    }

    /// <summary>
    /// A game is given every skill in both folders its agents look in, and given them again as they
    /// change: a file that says something else is written again, a file or a skill the engine no longer
    /// has is taken out; a file the same but for how its lines end, and one already the same, are left
    /// as they are; and the game's own skill is never touched.
    /// </summary>
    [Fact]
    public void AGameIsGivenTheEnginesSkills_AndKeepsItsOwn()
    {
        string own = Path.Combine(_home, ".claude", "skills", "my-level-rules", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);
        File.WriteAllText(own, "---\nname: my-level-rules\n---\n");

        AgentSkills.Write(_home);
        foreach (string folder in AgentSkills.Folders)
        {
            Assert.All(AgentSkills.Files, file => Assert.Equal(file.Value, File.ReadAllText(Path.Combine(_home, folder, file.Key))));
        }

        string ui = Path.Combine(_home, ".agents", "skills", "abyss-ui-and-input", "SKILL.md");
        string scenes = Path.Combine(_home, ".claude", "skills", "abyss-editing-scenes", "SKILL.md");
        string building = Path.Combine(_home, ".agents", "skills", "abyss-building-games", "SKILL.md");
        string extra = Path.Combine(_home, ".agents", "skills", "abyss-ui-and-input", "references", "old.md");
        string gone = Path.Combine(_home, ".claude", "skills", "abyss-old-skill", "SKILL.md");
        File.WriteAllText(ui, "edited");
        File.WriteAllText(scenes, AgentSkills.Files["abyss-editing-scenes/SKILL.md"].ReplaceLineEndings("\r\n"));
        Directory.CreateDirectory(Path.GetDirectoryName(extra)!);
        File.WriteAllText(extra, "a file the engine's skill no longer has");
        Directory.CreateDirectory(Path.GetDirectoryName(gone)!);
        File.WriteAllText(gone, "a skill the engine no longer has");
        var earlier = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(scenes, earlier);
        File.SetLastWriteTimeUtc(building, earlier);

        AgentSkills.Write(_home);
        Assert.Equal(AgentSkills.Files["abyss-ui-and-input/SKILL.md"], File.ReadAllText(ui));
        Assert.Equal((earlier, earlier), (File.GetLastWriteTimeUtc(scenes), File.GetLastWriteTimeUtc(building)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(extra)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(gone)));
        Assert.Equal("---\nname: my-level-rules\n---\n", File.ReadAllText(own));
    }

    [GeneratedRegex(@"\A---\nname: (?<name>[^\n]+)\ndescription: (?<description>[^\n]+)\n(?:[^\n]+\n)*?---\n")]
    private static partial Regex FrontMatter();

    [GeneratedRegex(@"https://abyssengine\.net/docs/manual/(?<page>[a-z0-9/-]+)")]
    private static partial Regex ManualLink();

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}
