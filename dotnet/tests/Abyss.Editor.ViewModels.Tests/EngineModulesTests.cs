using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's modules a build finds a game uses in what it packs: audio where any of its packs holds
/// a sound clip - an add-on's too, as it plays once downloaded - gamepads in every build, and the
/// interface where any holds a UI document, a style sheet or a font.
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
}
