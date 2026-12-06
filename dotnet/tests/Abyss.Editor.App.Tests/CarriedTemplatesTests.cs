using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The projects the editor carries beside it for the Hub to make games from.</summary>
public sealed class CarriedTemplatesTests
{
    /// <summary>
    /// Each carried template holds the engine's skills in both folders its agents look in, as the
    /// editor writes them into a game it opens, so a game's first commit has them and opening it
    /// changes nothing; and its notes for agents beside them.
    /// </summary>
    [Theory]
    [InlineData("3d")]
    [InlineData("2d")]
    public void ATemplateCarriesTheEnginesSkills(string name)
    {
        string template = Path.Combine(AppContext.BaseDirectory, "templates", name);
        Assert.True(File.Exists(Path.Combine(template, "AGENTS.md")));
        foreach (string folder in AgentSkills.Folders)
        {
            string skills = Path.Combine(template, folder);
            Assert.Equal(
                AgentSkills.Files.Keys.Order(StringComparer.Ordinal),
                Directory.EnumerateFiles(skills, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(skills, file).Replace('\\', '/')).Order(StringComparer.Ordinal));
            Assert.All(AgentSkills.Files, file => Assert.Equal(file.Value, File.ReadAllText(Path.Combine(skills, file.Key)).ReplaceLineEndings("\n")));
        }
    }
}
