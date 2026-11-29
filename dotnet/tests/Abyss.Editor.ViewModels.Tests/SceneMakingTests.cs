using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A scene made in the project browser: where it may be made, and what it starts with.</summary>
public sealed class SceneMakingTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-scene-making-{Guid.NewGuid():N}");

    public SceneMakingTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/scenes/main.scene", SceneJson.ToJson(new SceneDocument()));
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("shaders/glow.wgsl", "// glow");
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A scene is made anywhere under the assets, holding what a new scene holds, picked and with its
    /// name being typed; nowhere else, and not with no project.
    /// </summary>
    [Fact]
    public void ASceneIsMadeUnderTheAssets()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts", "shaders"]);
        project.ShadersFolder = "shaders";

        project.OpenFolder(project.FolderAt("shaders")!);
        Assert.Equal("A scene is made in the assets folder", project.Making.WhyNoScene);
        Assert.Null(project.Making.NewScene());
        Assert.False(project.TakesScenes(project.FolderAt("scripts")!));

        project.OpenFolder(project.FolderAt("assets/scenes")!);
        Assert.Null(project.Making.WhyNoScene);
        FileChange made = project.Making.NewScene()!;

        Assert.True(made.Done);
        Assert.Equal("made the scene assets/scenes/NewScene.scene", made.Said);
        Assert.Equal(SceneJson.ToJson(NewEntity.NewScene()), File.ReadAllText(In("assets/scenes/NewScene.scene")));
        Assert.Same(project.Picked, project.Renaming);
        Assert.Equal("NewScene.scene", project.Renaming?.Name);
        project.EndRename(false);
        Assert.Equal("assets/scenes/NewScene1.scene", project.Making.NewScene()!.To);

        Assert.True(project.TakesScenes(project.FolderAt("assets")!));
        Assert.Equal("No project is open, and a scene is made in its assets", new ProjectViewModel().Making.WhyNoScene);
    }

    /// <summary>
    /// A new scene holds a Main Camera, Bevy's, a unit up and ten back looking at the middle, sound
    /// heard from it, and a Directional Light as the hierarchy makes one - casting shadows, shining
    /// down at a slant - three units up; and the file says no more than that.
    /// </summary>
    [Fact]
    public void ANewSceneHoldsACameraAndALight()
    {
        SceneDocument scene = NewEntity.NewScene();
        Assert.Equal(["Main Camera", "Directional Light"], scene.Entities.Select(entity => entity.Name));
        Assert.Empty(scene.Assets);

        SceneEntity camera = scene.Entities[0];
        Assert.Equal(["Transform", "Camera3d", "AudioListener"], camera.Components.Select(component => component.Name));
        Assert.Equal(["translation.y=1", "translation.z=10"], Said(camera.Components[0].Fields));
        Assert.Empty(camera.Components[1].Fields);
        Assert.Empty(camera.Components[2].Fields);

        SceneEntity light = scene.Entities[1];
        SceneEntity made = NewEntity.DirectionalLight.Written("Directional Light", atTop: true);
        Assert.Equal(["Transform", "DirectionalLight"], light.Components.Select(component => component.Name));
        Assert.Equal(["shadow_maps_enabled=1"], Said(light.Components[1].Fields));
        Assert.Equal(["translation.y=3", .. Said(made.Components[0].Fields)], Said(light.Components[0].Fields));
        Assert.Equal(5, light.Components[0].Fields.Count);

        string text = SceneJson.ToJson(scene);
        Assert.Contains("\"abyssScene\": 1", text, StringComparison.Ordinal);
        Assert.Equal(text, SceneJson.ToJson(SceneJson.Parse(text)));
    }

    /// <summary>Each field as its name and its numbers, to compare by what they say.</summary>
    private static IEnumerable<string> Said(IEnumerable<SceneField> fields) =>
        fields.Select(field => $"{field.Name}={string.Join(",", field.Values.Select(value => value.Number))}");

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));
}
