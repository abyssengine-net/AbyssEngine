using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// 2D lights from C#: how lit a point is through <c>world.Lights2D</c> — a scene's Global Light 2D
/// everywhere, its Point Light 2D falling off to its radius, a Tilemap casting a shadow and lit
/// itself, a light hidden lighting nothing — and a point that is not one refused.
/// </summary>
public sealed class Lights2DTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-lights2d-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public Lights2DTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A point is lit by the Global Light 2D wherever it is, and by the torch falling off evenly to
    /// its radius; behind the wall — a Tilemap casting — only by the Global Light, the wall itself lit;
    /// brightness weighing the three alike for white light.
    /// </summary>
    [Fact]
    public void APointIsLitThroughTheShadowsItIsDrawnWith()
    {
        (World world, List<ulong> entities) = Made(
            """{ "name": "Global Light 2D", "components": { "GlobalLight2D": { "intensity": 0.25 } } }""",
            """{ "name": "Torch", "components": { "Transform": {}, "PointLight2D": {} } }""",
            """{ "name": "Wall", "components": { "Transform": { "translation.x": 1.0 }, "Tilemap": {}, "ShadowCaster2D": {} } }""");
        ulong wall = entities[2];
        world.Tilemaps.SetTiles(wall, [new PlacedTile(0, -1, new Tile(1)), new PlacedTile(0, 0, new Tile(1))]);
        world.RunBevyFrame();

        AssertLit(0.25f, world.Lights2D.LightAt(new Vector2(30f, 0f)));
        AssertLit(0.75f, world.Lights2D.LightAt(new Vector2(-2f, 0f)));
        AssertLit(0.25f, world.Lights2D.LightAt(new Vector2(3f, 0f)));
        AssertLit(0.25f + (1f - (1.5f / 4f)), world.Lights2D.LightAt(new Vector2(1.5f, 0f)));
        Assert.Equal(0.75f, world.Lights2D.BrightnessAt(new Vector2(-2f, 0f)), 4);
    }

    /// <summary>A torch hidden lights nothing: the point under it is dark.</summary>
    [Fact]
    public void AHiddenLightLightsNothing()
    {
        (World world, _) = Made("""{ "name": "Torch", "components": { "Transform": {}, "Visibility": { "": "Hidden" }, "PointLight2D": {} } }""");
        AssertLit(0f, world.Lights2D.LightAt(Vector2.Zero));
    }

    /// <summary>A point that is not one is refused.</summary>
    [Fact]
    public void APointThatIsNotOneIsRefused()
    {
        (World world, _) = Made("""{ "name": "Torch", "components": { "Transform": {}, "PointLight2D": {} } }""");
        AbyssException refused = Assert.Throws<AbyssException>(() => world.Lights2D.LightAt(new Vector2(float.NaN, 0f)));
        Assert.Equal(AbyssStatus.InvalidLight, refused.Status);
    }

    private static void AssertLit(float expected, Vector3 light)
    {
        Assert.Equal(expected, light.X, 4);
        Assert.Equal(expected, light.Y, 4);
        Assert.Equal(expected, light.Z, 4);
    }

    private (World World, List<ulong> Entities) Made(params string[] entities)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 9,
              "assets": [],
              "entities": [{{string.Join(",", entities)}}]
            }
            """), world.CreateScene(), AssetDatabase.Open(_root), PrefabSource.None);
        world.RunBevyFrame();
        return (world, [.. loaded.Entities]);
    }
}
