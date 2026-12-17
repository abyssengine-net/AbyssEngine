using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The projects a new game starts as, in the repository's <c>templates</c>, which the editor carries
/// and the Hub makes a game from: each a game of this engine version with a <c>template.json</c> the
/// website takes, opening on a first scene made as File > New Scene makes one.
/// </summary>
public sealed class ProjectTemplatesTests
{
    public static TheoryData<string, string, bool> Templates => new()
    {
        { "3d", "abyss.3d", false },
        { "2d", "abyss.2d", true },
    };

    [Theory]
    [InlineData("3d", new[] { "abyss.physics2d", "abyss.physics3d" })]
    [InlineData("2d", new[] { "abyss.physics2d" })]
    public void ATemplate_ListsTheEnginesPhysics_AtTheVersionsTheEngineHasNow(string folder, string[] packages)
    {
        string template = Path.Combine(Repository(), "templates", folder);
        IReadOnlyDictionary<string, ListedPackage> listed = PackageList.Read(template);
        Assert.Equal(packages, listed.Keys.Order(StringComparer.Ordinal));
        foreach (ListedPackage package in listed.Values)
        {
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repository(), "packages", package.Id, "package.json")));
            Assert.Equal((manifest.RootElement.GetProperty("version").GetString(), PackageSource.Abyss), (package.Version, package.From));
        }
    }

    /// <summary>
    /// A template has what the editor writes as it first opens a game made from it, so the game's
    /// first commit has nothing changed after: its packages/.gitignore as the editor writes it once
    /// the packages it lists are restored, checked out as written; its .gitignore the engine's for a
    /// game, which leaves out the solution each build writes; and VS Code's settings, what it is told
    /// of the engine's CSS and its suggested extensions, as the editor writes them.
    /// </summary>
    [Theory]
    [InlineData("3d")]
    [InlineData("2d")]
    public void ATemplate_HasWhatTheEditorWritesAsItFirstOpens(string folder)
    {
        string template = Path.Combine(Repository(), "templates", folder);
        IEnumerable<string> engines = PackageList.Read(template).Values.Where(package => package.From == PackageSource.Abyss).Select(package => package.Id);
        Assert.Equal(PackageIgnore.TextOf(engines), File.ReadAllText(PackageIgnore.FileIn(template)));
        Assert.Equal(VersionControlViewModel.GameIgnore, File.ReadAllText(Path.Combine(template, ".gitignore")).ReplaceLineEndings("\n"));
        Assert.Contains("/*.slnx", VersionControlViewModel.GameIgnore, StringComparison.Ordinal);
        Assert.Contains("\n/Directory.Solution.targets\n", VersionControlViewModel.GameIgnore, StringComparison.Ordinal);
        Assert.Contains("\n.claude/settings.local.json\n", VersionControlViewModel.GameIgnore, StringComparison.Ordinal);

        // Notes for its agents, which Claude Code reads through CLAUDE.md, pointing at the folders the
        // editor writes the engine's skills into (the editor's build carries them in the template too).
        string notes = File.ReadAllText(Path.Combine(template, "AGENTS.md"));
        Assert.All(AgentSkills.Folders, folder => Assert.Contains($"`{folder}/`", notes, StringComparison.Ordinal));
        Assert.Contains($"`{AgentSkills.Prefix}`", notes, StringComparison.Ordinal);
        Assert.Equal("@AGENTS.md\n", File.ReadAllText(Path.Combine(template, "CLAUDE.md")).ReplaceLineEndings("\n"));

        // VS Code's settings as the editor writes them, so a game's first commit has them and opening it changes nothing.
        string written = Path.Combine(Path.GetTempPath(), $"abyss-template-vscode-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(written);
            if (Directory.Exists(Path.Combine(template, "rust")))
            {
                Directory.CreateDirectory(Path.Combine(written, "rust"));
            }

            CodeEditorSettings.Write(written);
            foreach (string file in (string[])["settings.json", "extensions.json", CodeEditorSettings.CssData])
            {
                Assert.Equal(
                    File.ReadAllText(Path.Combine(written, CodeEditorSettings.Folder, file)),
                    File.ReadAllText(Path.Combine(template, CodeEditorSettings.Folder, file)).ReplaceLineEndings("\n"));
            }
        }
        finally
        {
            Directory.Delete(written, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void ATemplate_IsAGameOfThisEngine_ItsManifestAsTheWebsiteReadsIt(string folder, string id, bool twoD)
    {
        string template = Path.Combine(Repository(), "templates", folder);
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(template, "template.json")));
        JsonElement root = manifest.RootElement;
        Assert.Equal(1, root.GetProperty("abyssTemplate").GetInt32());
        Assert.Equal(id, root.GetProperty("id").GetString());
        Assert.Equal("^0.1", root.GetProperty("engine").GetString());
        foreach (string said in (string[])["version", "displayName", "description", "category"])
        {
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty(said).GetString()), said);
        }

        // A category of the store's Templates, and the keyword the Hub tells a 2D template by.
        string category = root.GetProperty("category").GetString()!;
        Assert.NotNull(StoreCategories.Of(category));
        Assert.StartsWith(StoreCategories.TemplatesGroup + "/", category, StringComparison.Ordinal);
        string[] keywords = [.. root.GetProperty("keywords").EnumerateArray().Select(keyword => keyword.GetString()!)];
        Assert.Equal(twoD, keywords.Contains("2d"));

        // Its project, by the name the Hub replaces, made with the engine of this version.
        string name = root.GetProperty("projectName").GetString()!;
        string engine = typeof(StartScene).Assembly.GetName().Version!.ToString(3);
        Assert.Equal($"<Project Sdk=\"AbyssEngine.Sdk/{engine}\" />", File.ReadAllText(Path.Combine(template, name + ".csproj")).Trim());
        Assert.Contains($"\"engine\": \"{engine}\"", File.ReadAllText(Path.Combine(template, "settings", "project.json")), StringComparison.Ordinal);
        Assert.Contains($"namespace {name};", File.ReadAllText(Path.Combine(template, "scripts", "Program.cs")), StringComparison.Ordinal);
        Assert.Contains("[STAThread]", File.ReadAllText(Path.Combine(template, "scripts", "Program.cs")), StringComparison.Ordinal);
        Assert.Contains("/Cargo.lock", File.ReadAllText(Path.Combine(template, ".gitignore")), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void ATemplate_OpensOnItsFirstScene_AsNewSceneMakesIt(string folder, string id, bool twoD)
    {
        _ = id;
        string template = Path.Combine(Repository(), "templates", folder);
        string assets = Path.Combine(template, "assets");
        string first = StartScene.Of(template, assets, AssetDatabase.Open(assets, mint: false))!;
        Assert.Equal("scenes/Main.scene", first);
        Assert.Equal(twoD, StartScene.TwoD(Path.Combine(assets, first)));

        // Named in the build as it is, by its path as well as its identity, as the editor writes a build's scenes.
        BuildScene listed = BuildSettings.Read(template).FirstScene!;
        Assert.Equal((first, AssetDatabase.Open(assets, mint: false).IdOf(first)), (listed.Path, listed.Guid));

        // What File > New Scene's template of the same kind makes, each entity with an id of its own.
        using FileStream stream = File.OpenRead(Path.Combine(assets, first));
        SceneDocument document = SceneJson.Read(stream);
        Assert.All(document.Entities, entity => Assert.NotNull(entity.Id));
        SceneDocument made = (twoD ? SceneTemplate.TwoDimensional : SceneTemplate.Basic).Document();
        Assert.Equal(Shape(made), Shape(document));
    }

    /// <summary>A scene as it is written, less the ids a saved one gives its entities.</summary>
    private static string Shape(SceneDocument document) => Regex.Replace(SceneJson.ToJson(document), @"""id"": \d+,\s*", string.Empty);

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}

/// <summary>The scene the editor opens a game on when it is asked for none, and whether it is seen in 2D.</summary>
public sealed class StartSceneTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-start-scene-{Guid.NewGuid():N}");

    public StartSceneTests() => Directory.CreateDirectory(Path.Combine(_game, "assets", "levels"));

    public void Dispose() => Directory.Delete(_game, recursive: true);

    private string Assets => Path.Combine(_game, "assets");

    [Fact]
    public void TheFirstTickedSceneOfTheBuild_FoundByItsIdentityWhereItWasMoved()
    {
        Scene("levels/one.scene", "11111111111111111111111111111111", "Camera3d");
        Scene("levels/two.scene", "22222222222222222222222222222222", "Camera3d");
        Build(("scenes/one.scene", "11111111111111111111111111111111", false), ("scenes/two.scene", "22222222222222222222222222222222", true));
        Assert.Equal("levels/two.scene", StartScene.Of(_game, Assets, AssetDatabase.Open(Assets, mint: false)));
    }

    [Fact]
    public void NoBuild_NoSceneThere_OrSettingsUnread_OpenNone()
    {
        Assert.Null(StartScene.Of(_game, Assets, AssetDatabase.Open(Assets, mint: false)));

        Build(("levels/gone.scene", "33333333333333333333333333333333", true));
        Assert.Null(StartScene.Of(_game, Assets, AssetDatabase.Open(Assets, mint: false)));

        File.WriteAllText(Path.Combine(_game, "settings", "build.json"), "{ not json");
        Assert.Null(StartScene.Of(_game, Assets, AssetDatabase.Open(Assets, mint: false)));
    }

    [Fact]
    public void AScene_IsSeenIn2D_WhereEveryCameraIs2D_In3DWhereOneIs3D_AndAsLeftWithNone()
    {
        Assert.True(StartScene.TwoD(Scene("levels/sprites.scene", "44444444444444444444444444444444", "Camera2d")));
        Assert.False(StartScene.TwoD(Scene("levels/world.scene", "55555555555555555555555555555555", "Camera3d")));
        Assert.False(StartScene.TwoD(Scene("levels/both.scene", "66666666666666666666666666666666", "Camera2d", "Camera3d")));
        Assert.Null(StartScene.TwoD(Scene("levels/none.scene", "77777777777777777777777777777777")));
        File.WriteAllText(Path.Combine(Assets, "levels", "broken.scene"), "{ not a scene");
        Assert.Null(StartScene.TwoD(Path.Combine(Assets, "levels", "broken.scene")));
    }

    /// <summary>A scene of an entity a camera each, with its sidecar; its file.</summary>
    private string Scene(string path, string guid, params string[] cameras)
    {
        string file = Path.Combine(Assets, path);
        string entities = string.Join(",", cameras.Select(camera => $$"""{ "name": "{{camera}}", "transform": {}, "components": { "{{camera}}": {} } }"""));
        File.WriteAllText(file, $$"""{ "abyssScene": 1, "assets": [], "entities": [{{entities}}] }""");
        File.WriteAllText(file + AssetDatabase.Sidecar, $$"""{ "version": 1, "guid": "{{guid}}" }""");
        return file;
    }

    private void Build(params (string Path, string Guid, bool Enabled)[] scenes)
    {
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        string listed = string.Join(",", scenes.Select(scene => $$"""{ "path": "{{scene.Path}}", "guid": "{{scene.Guid}}", "enabled": {{(scene.Enabled ? "true" : "false")}} }"""));
        File.WriteAllText(Path.Combine(_game, "settings", "build.json"), $$"""{ "abyssBuild": 1, "scenes": [{{listed}}] }""");
    }
}
