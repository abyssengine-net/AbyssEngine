using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's modules a build finds a game uses in what it packs: audio where any of its packs holds
/// a sound clip - an add-on's too, as it plays once downloaded - and gamepads in every build.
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
}
