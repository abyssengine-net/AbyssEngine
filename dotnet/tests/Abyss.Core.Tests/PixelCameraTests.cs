using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A Pixel Perfect Camera from C#: what a scene says of it read and written back, the scale it is
/// enlarged by the engine's and never written; and a point of a camera's screen asked of the world,
/// nothing where the camera has no picture yet, and bits that pack no entity or a point that is not
/// one refused.
/// </summary>
public sealed class PixelCameraTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-pixel-camera-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PixelCameraTests() => Directory.CreateDirectory(_root);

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
    /// Its Pixels Per Unit, Reference Resolution, Fit and Glide are what the scene said and are written
    /// back; its Scale is left out, the engine working it out where it is shown.
    /// </summary>
    [Fact]
    public void ASceneKeepsWhatItSaysAndNotItsScale()
    {
        (World world, ulong camera) = Made(
            """{ "name": "Main Camera", "transform": {}, "components": { "Camera2d": {}, "PixelPerfectCamera": { "pixels_per_unit": 32.0, "reference_resolution.x": 480, "reference_resolution.y": 270, "fit": "MoreOfTheLevel", "glide": false, "scale": 7.0 } } }""");
        string path = Path.Combine(_root, "pixel.scene");
        SceneFile.Save(world, [camera], path);
        string written = File.ReadAllText(path);
        Assert.Contains("\"pixels_per_unit\": 32", written, StringComparison.Ordinal);
        Assert.Contains("\"reference_resolution.x\": 480", written, StringComparison.Ordinal);
        Assert.Contains("MoreOfTheLevel", written, StringComparison.Ordinal);
        Assert.Contains("\"glide\": 0", written, StringComparison.Ordinal);
        Assert.DoesNotContain("scale", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// A camera whose projection Bevy has not worked out — a world drawing nothing — sees no point;
    /// bits that pack no entity, and a point that is not one, are refused.
    /// </summary>
    [Fact]
    public void ACamerasScreenIsAskedOfTheWorld()
    {
        (World world, ulong camera) = Made("""{ "name": "Main Camera", "transform": {}, "components": { "Camera2d": {} } }""");
        Assert.Null(world.ScreenToWorld(camera, new Vector2(10f, 10f)));
        Assert.Null(world.WorldToScreen(camera, Vector3.Zero));
        Assert.Null(world.ScreenRay(camera, new Vector2(10f, 10f)));
        Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.ScreenRay(camera, new Vector2(0f, float.NaN))).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.ScreenToWorld(0, Vector2.Zero)).Status);
        Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.ScreenToWorld(camera, new Vector2(float.NaN, 0f))).Status);
        Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.WorldToScreen(camera, new Vector3(0f, float.PositiveInfinity, 0f))).Status);
    }

    private (World World, ulong Camera) Made(string entity)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [{{entity}}]
            }
            """), world.CreateScene(), AssetDatabase.Open(_root), PrefabSource.None);
        world.RunBevyFrame();
        return (world, loaded.Entities[0]);
    }
}
