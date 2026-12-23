using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's modules a build finds a game uses in what it packs: audio where any of its packs holds
/// a sound clip - an add-on's too, as it plays once downloaded - gamepads in every build, the
/// interface where any holds a UI document, a style sheet or a font, and 3D where any holds a model or
/// a scene that draws in 3D.
/// </summary>
public sealed class EngineModulesTests
{
    private static PackMade Pack(bool addOn, params string[] held) =>
        new($"{(addOn ? "level2" : "game")}.abypack", addOn ? "level2" : "game", new PackWritten(held.Length, 0, 0), held.Length, 0)
        {
            Held = new HashSet<string>(held),
            AddOn = addOn,
        };

    private static PackBuilt Built(params PackMade[] packs) => new("game.abypack", new PackWritten(0, 0, 0), []) { Packs = packs };

    [Fact]
    public void AGameUsesSoundWhereAnyPackHoldsAClip()
    {
        Assert.Equal([EngineModules.Gamepads], EngineModules.Found(Built(Pack(false, "scenes/main.scene", "textures/hero.png"))));
        Assert.Equal([EngineModules.Audio, EngineModules.Gamepads], EngineModules.Found(Built(Pack(false, "scenes/main.scene", "audio/hit.OGG"))));
        Assert.Equal(
            [EngineModules.Audio, EngineModules.Gamepads],
            EngineModules.Found(Built(Pack(false, "scenes/main.scene"), Pack(true, "music/level2.flac"))));
        Assert.Equal([EngineModules.Gamepads], EngineModules.Found(Built()));
    }

    [Fact]
    public void AGameUsesTheInterfaceWhereAnyPackHoldsADocumentASheetOrAFont()
    {
        Assert.Equal([EngineModules.Gamepads, EngineModules.Ui], EngineModules.Found(Built(Pack(false, "scenes/main.scene", "ui/menu.UI"))));
        Assert.Equal([EngineModules.Gamepads, EngineModules.Ui], EngineModules.Found(Built(Pack(false, "ui/theme.css"))));
        Assert.Equal([EngineModules.Gamepads, EngineModules.Ui], EngineModules.Found(Built(Pack(false, "scenes/main.scene"), Pack(true, "fonts/title.otf"))));
        Assert.Equal(
            [EngineModules.Audio, EngineModules.Gamepads, EngineModules.Ui],
            EngineModules.Found(Built(Pack(false, "audio/click.wav", "fonts/body.ttf"))));
        Assert.Equal([EngineModules.Gamepads], EngineModules.Found(Built(Pack(false, "scenes/ui.scene", "textures/ui.png"))));
    }

    [Fact]
    public void AGameUses3DWhereAPackHoldsAModelOrAScene3DDraws()
    {
        Assert.Equal([EngineModules.Gamepads, EngineModules.ThreeD], EngineModules.Found(Built(Pack(false, "scenes/main.scene", "models/fox.GLB"))));
        PackMade drawn = Pack(true, "scenes/level2.scene") with { Modules = new HashSet<string> { EngineModules.ThreeD } };
        Assert.Equal([EngineModules.Gamepads, EngineModules.ThreeD], EngineModules.Found(Built(Pack(false, "scenes/main.scene"), drawn)));
        Assert.Equal([EngineModules.Gamepads], EngineModules.Found(Built(Pack(false, "scenes/main.scene", "textures/hero.png"))));
    }

    /// <summary>A game draws clouds where a scene or prefab it packs needs them, and so 3D, whose cameras draw them.</summary>
    [Fact]
    public void AGameUsesCloudsAnd3DWhereASceneNeedsThem()
    {
        PackMade cloudy = Pack(false, "scenes/main.scene") with { Modules = new HashSet<string> { EngineModules.Clouds } };
        Assert.Equal([EngineModules.Gamepads, EngineModules.ThreeD, EngineModules.Clouds], EngineModules.Found(Built(cloudy)));
        PackMade drawn = Pack(false, "scenes/main.scene") with { Modules = new HashSet<string> { EngineModules.ThreeD } };
        Assert.Equal([EngineModules.Gamepads, EngineModules.ThreeD], EngineModules.Found(Built(drawn)));
    }

    /// <summary>A game plays video where any pack holds one, and so sound, which a video's tracks play through.</summary>
    [Fact]
    public void AGameUsesVideoAndSoundWhereAPackHoldsAVideo()
    {
        Assert.Equal(
            [EngineModules.Audio, EngineModules.Gamepads, EngineModules.Video],
            EngineModules.Found(Built(Pack(false, "scenes/main.scene", "videos/intro.MP4"))));
        Assert.Equal(
            [EngineModules.Audio, EngineModules.Gamepads, EngineModules.Video],
            EngineModules.Found(Built(Pack(false, "scenes/main.scene"), Pack(true, "cutscenes/end.m4v"))));
        Assert.Equal([EngineModules.Gamepads], EngineModules.Found(Built(Pack(false, "videos/intro.mov"))));
    }

    /// <summary>
    /// What the build wrote of the modules it built the executable with is read back, the last such
    /// line, and said in the log with what was left out.
    /// </summary>
    [Fact]
    public void TheModulesABuildSaysItBuiltWithAreReadAndSaid()
    {
        const string Output = "  Restored\n  abyss: the engine's modules in this build: gamepads, ui\r\n  abyss: built game.exe\n";
        Assert.Equal([EngineModules.Gamepads, EngineModules.Ui], EngineModules.Said(Output));
        Assert.Equal([], EngineModules.Said("abyss: the engine's modules in this build: none\n"));
        Assert.Null(EngineModules.Said("  Restored\n  abyss: built game.exe\n"));

        Assert.Equal(
            "Orbit's executable has the engine's modules gamepads and ui, and is built without audio, 3d, clouds and video, as nothing in it uses them",
            EngineModules.Told("Orbit", [EngineModules.Gamepads, EngineModules.Ui]));
        Assert.Equal("Orbit's executable has the engine's modules audio, gamepads, ui, 3d, clouds and video", EngineModules.Told("Orbit", EngineModules.All));
        Assert.Equal(
            "Orbit's executable has the engine's modules none, and is built without audio, gamepads, ui, 3d, clouds and video, as nothing in it uses them",
            EngineModules.Told("Orbit", []));
    }

    [Fact]
    public void AScene3DDrawsIsOneWithAMeshA3DComponentOrSomethingNotFlat()
    {
        static SceneComponent Component(string name, params SceneField[] fields) => new() { Name = name, Fields = [.. fields] };
        static SceneDocument Holding(params SceneEntity[] entities)
        {
            var document = new SceneDocument();
            document.Entities.AddRange(entities);
            return document;
        }

        SceneField flat = new("flat", [FieldValue.Whole(1L)]);
        SceneField notFlat = new("flat", [FieldValue.Whole(0L)]);

        // A 2D scene: a 2D camera, a sprite, and what draws flat among sprites.
        SceneDocument twoD = Holding(
            new SceneEntity { Components = [Component("Camera2d"), Component("Transform")] },
            new SceneEntity { Components = [Component("Sprite"), Component("ParticleEmitter", flat), Component("Line", flat)] });
        Assert.Empty(EngineModules.OfScene(twoD));

        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Mesh = "Cube" })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Material = "materials/stone.mat" })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("Camera3d")] })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("PointLight")] })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("Terrain")] })));
        Assert.Equal(
            [EngineModules.ThreeD, EngineModules.Clouds],
            EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("Camera3d"), Component("Clouds")] })));

        // Drawn in 3D unless flat, by default too.
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("ParticleEmitter", notFlat)] })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("Trail")] })));
        Assert.Equal([EngineModules.ThreeD], EngineModules.OfScene(Holding(new SceneEntity { Components = [Component("UiPanel")] })));
    }
}
