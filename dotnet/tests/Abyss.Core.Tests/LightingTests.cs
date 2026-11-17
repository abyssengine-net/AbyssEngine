using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene's lights changed as a game plays: a light's color and strength, and the ambient light a
/// camera sees by, read back as told; what is no light or no camera, and a strength less than
/// nothing, refused.
/// </summary>
public sealed class LightingTests
{
    private static ulong Spawned(World world, string component)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(entity, world.ComponentByName(component)!.Value));
        return entity;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"{actual} is not {expected}");

    /// <summary>
    /// A directional light and a point light take the color and strength told, each keeping its own
    /// kind; an entity that is no light, and a strength below nothing, are refused, the light as it was.
    /// </summary>
    [Fact]
    public void ALightTakesItsColorAndStrength()
    {
        using World world = World.Create();
        ulong sun = Spawned(world, "DirectionalLight");
        ulong lamp = Spawned(world, "PointLight");

        world.SetLight(sun, new Vector3(1f, 0.6f, 0.3f), 400f);
        SceneLight evening = world.LightOf(sun);
        Assert.Equal((LightKind.Directional, 400f), (evening.Kind, evening.Intensity));
        AssertNear(new Vector3(1f, 0.6f, 0.3f), evening.Color);

        world.SetLight(lamp, Vector3.One, 800f);
        Assert.Equal((LightKind.Point, 800f), (world.LightOf(lamp).Kind, world.LightOf(lamp).Intensity));

        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(sun, Vector3.One, -1f)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(sun, new Vector3(float.NaN, 1f, 1f), 10f)).Status);
        Assert.Equal(400f, world.LightOf(sun).Intensity);

        ulong camera = Spawned(world, "Camera3d");
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(camera, Vector3.One, 10f)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.LightOf(camera)).Status);
    }

    /// <summary>
    /// A camera sees by the world's ambient light until it is given its own, then by that, read back
    /// as told, and by the world's again for null; an entity that is no camera is refused.
    /// </summary>
    [Fact]
    public void ACameraSeesByItsOwnAmbientLight()
    {
        using World world = World.Create();
        ulong camera = Spawned(world, "Camera3d");
        Assert.Null(world.AmbientLightOf(camera));

        var night = new AmbientLighting(new Vector3(0.35f, 0.45f, 0.8f), 60f);
        world.SetAmbientLight(camera, night);
        AmbientLighting told = world.AmbientLightOf(camera)!.Value;
        Assert.Equal(60f, told.Brightness);
        AssertNear(night.Color, told.Color);

        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetAmbientLight(camera, night with { Brightness = -5f })).Status);
        Assert.Equal(60f, world.AmbientLightOf(camera)!.Value.Brightness);

        world.SetAmbientLight(camera, null);
        Assert.Null(world.AmbientLightOf(camera));

        ulong sun = Spawned(world, "DirectionalLight");
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetAmbientLight(sun, night)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.AmbientLightOf(sun)).Status);
    }
}
