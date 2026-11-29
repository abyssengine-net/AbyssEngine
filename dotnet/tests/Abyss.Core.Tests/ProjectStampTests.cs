using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// The engine's version - one number for its C# and its Rust - and the stamp a project keeps of the
/// engine it was last opened with, <c>settings/project.json</c>.
/// </summary>
public sealed class ProjectStampTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-project-stamp-{Guid.NewGuid():N}");

    public ProjectStampTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>The engine's C# and its Rust say the same version: one number, set in one place each and held together here.</summary>
    [Fact]
    public void TheEngineIsOneVersion()
    {
        Assert.Equal(WindowsIcon.EngineVersionOfRust(), EngineVersion.Current);
        Assert.Matches(@"^\d+\.\d+\.\d+$", EngineVersion.Current);
    }

    /// <summary>Versions compare part by part as numbers, so 0.10.0 is after 0.9.0; what is missing is nothing.</summary>
    [Theory]
    [InlineData("0.1.0", "0.1.0", 0)]
    [InlineData("0.1.0", "0.2.0", -1)]
    [InlineData("0.10.0", "0.9.0", 1)]
    [InlineData("1", "0.9.9", 1)]
    [InlineData("1.0", "1.0.0", 0)]
    [InlineData("0.1.0-preview", "0.1.0", 0)]
    [InlineData("0.1.1", "0.1.0", 1)]
    public void VersionsCompareAsNumbers(string a, string b, int sign)
    {
        Assert.Equal(sign, Math.Sign(EngineVersion.Compare(a, b)));
        Assert.Equal(-sign, Math.Sign(EngineVersion.Compare(b, a)));
    }

    /// <summary>A project never stamped has none; one stamped is read back as written, its file as a person would write it.</summary>
    [Fact]
    public void AStampIsWrittenAndReadBack()
    {
        Assert.Null(ProjectStamp.Read(_root));
        Assert.Equal(ProjectAge.Unstamped, ProjectStamp.AgeOf(ProjectStamp.Read(_root)));

        ProjectStamp.Now.Write(_root);

        Assert.Equal(ProjectStamp.Now, ProjectStamp.Read(_root));
        Assert.Equal(
            $"{{\n  \"abyssProject\": 1,\n  \"engine\": \"{EngineVersion.Current}\"\n}}\n",
            File.ReadAllText(ProjectStamp.FileIn(_root)));
    }

    /// <summary>
    /// What keeps the game's history is read and written as <c>"versionControl"</c>, and left out where
    /// it names none; what this build does not know of the file is kept as it is written again.
    /// </summary>
    [Fact]
    public void VersionControlIsKeptAndWhatIsNotKnownToo()
    {
        Directory.CreateDirectory(Path.Combine(_root, BuildSettings.FolderName));
        File.WriteAllText(ProjectStamp.FileIn(_root), """{ "abyssProject": 1, "cloud": { "build": true }, "engine": "0.0.1", "versionControl": "none" }""");

        ProjectStamp read = Assert.IsType<ProjectStamp>(ProjectStamp.Read(_root));
        Assert.Equal(ProjectStamp.NoVersionControl, read.VersionControl);

        (read with { Engine = "0.0.2", VersionControl = ProjectStamp.Git }).Write(_root);
        Assert.Equal(
            "{\n  \"abyssProject\": 1,\n  \"engine\": \"0.0.2\",\n  \"versionControl\": \"git\",\n  \"cloud\": {\n    \"build\": true\n  }\n}\n",
            File.ReadAllText(ProjectStamp.FileIn(_root)));
        Assert.Equal(ProjectStamp.Git, ProjectStamp.Read(_root)?.VersionControl);

        (read with { VersionControl = null }).Write(_root);
        string written = File.ReadAllText(ProjectStamp.FileIn(_root));
        Assert.DoesNotContain("versionControl", written, StringComparison.Ordinal);
        Assert.Contains("\"cloud\"", written, StringComparison.Ordinal);
        Assert.Null(ProjectStamp.Read(_root)?.VersionControl);
    }

    /// <summary>
    /// The online project a game is linked to is read and written as <c>"onlineProject"</c>, kept by whatever writes
    /// the stamp again, and left out where there is none; an id that is not one links nothing.
    /// </summary>
    [Fact]
    public void TheOnlineProjectIsKeptAsTheStampIsWrittenAgain()
    {
        var project = Guid.Parse("01a1ecfa-66e0-7976-92a5-95fbc535db5f");
        (ProjectStamp.Now with { OnlineProject = project }).Write(_root);
        Assert.Contains("\"onlineProject\": \"01a1ecfa-66e0-7976-92a5-95fbc535db5f\"", File.ReadAllText(ProjectStamp.FileIn(_root)), StringComparison.Ordinal);

        ProjectStamp read = ProjectStamp.Read(_root)!;
        Assert.Equal(project, read.OnlineProject);
        (read with { Engine = "0.0.2", VersionControl = ProjectStamp.Git }).Write(_root);
        Assert.Equal(project, ProjectStamp.Read(_root)!.OnlineProject);

        (read with { OnlineProject = null }).Write(_root);
        Assert.DoesNotContain("onlineProject", File.ReadAllText(ProjectStamp.FileIn(_root)), StringComparison.Ordinal);

        File.WriteAllText(ProjectStamp.FileIn(_root), """{ "abyssProject": 1, "engine": "0.0.1", "onlineProject": "not a project" }""");
        Assert.Null(ProjectStamp.Read(_root)!.OnlineProject);
    }

    /// <summary>A project made with an older engine is older, one made with a newer is newer, and one made with this is the same.</summary>
    [Fact]
    public void AProjectIsOlderNewerOrTheSame()
    {
        Assert.Equal(ProjectAge.Same, ProjectStamp.AgeOf(ProjectStamp.Now));
        Assert.Equal(ProjectAge.Older, ProjectStamp.AgeOf(new ProjectStamp("0.0.1")));
        Assert.Equal(ProjectAge.Newer, ProjectStamp.AgeOf(new ProjectStamp("999.0.0")));
    }

    /// <summary>What is not a stamp is refused, saying why.</summary>
    [Theory]
    [InlineData("""{ "engine": "0.1.0" }""", "abyssProject")]
    [InlineData("""{ "abyssProject": 1 }""", "names no engine")]
    [InlineData("""{ "abyssProject": 1, "engine": "" }""", "names no engine")]
    [InlineData("not json", "not a project file")]
    public void WhatIsNotAStampIsRefused(string json, string said)
    {
        Directory.CreateDirectory(Path.Combine(_root, BuildSettings.FolderName));
        File.WriteAllText(ProjectStamp.FileIn(_root), json);

        FormatException refused = Assert.Throws<FormatException>(() => ProjectStamp.Read(_root));

        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }
}
