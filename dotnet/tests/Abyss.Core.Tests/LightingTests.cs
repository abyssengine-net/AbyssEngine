using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene's lights changed as a game plays: a light's color and strength, the sun a directional
/// light is, and the ambient light a camera sees by, read back as told; what is no light or no
/// camera, and a strength less than nothing, refused.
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

    private static void AssertNear(Color expected, Color actual) =>
        Assert.True(
            Vector3.Distance(new Vector3(expected.R, expected.G, expected.B), new Vector3(actual.R, actual.G, actual.B)) < 1e-4f,
            $"{actual} is not {expected}");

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

        world.SetLight(sun, new Color(1f, 0.6f, 0.3f), 400f);
        SceneLight evening = world.LightOf(sun);
        Assert.Equal((LightKind.Directional, 400f), (evening.Kind, evening.Intensity));
        AssertNear(new Color(1f, 0.6f, 0.3f), evening.Color);

        world.SetLight(lamp, Color.White, 800f);
        Assert.Equal((LightKind.Point, 800f), (world.LightOf(lamp).Kind, world.LightOf(lamp).Intensity));

        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(sun, Color.White, -1f)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(sun, new Color(float.NaN, 1f, 1f), 10f)).Status);
        Assert.Equal(400f, world.LightOf(sun).Intensity);

        ulong camera = Spawned(world, "Camera3d");
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetLight(camera, Color.White, 10f)).Status);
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

        var night = new AmbientLighting(new Color(0.35f, 0.45f, 0.8f), 60f);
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

    /// <summary>
    /// A directional light is no sun until it is made one, then the sun told, through the air or not,
    /// laid out as the engine reads it, and no sun again for null; a disk not wider than nothing, or a brightness, a glare or shafts
    /// below nothing is refused, the sun as it was, and so is what is no directional light.
    /// </summary>
    [Fact]
    public void ADirectionalLightIsTheSunItIsTold()
    {
        Assert.Equal(20, System.Runtime.CompilerServices.Unsafe.SizeOf<LightSun>());
        using World world = World.Create();
        ulong sun = Spawned(world, "DirectionalLight");
        Assert.Null(world.SunOf(sun));

        LightSun wide = LightSun.Default with { DiskSize = 2f, DiskBrightness = 3f, Glare = 0.5f, Shafts = 0.25f };
        world.SetSun(sun, wide);
        Assert.Equal(wide, world.SunOf(sun));
        world.SetSun(sun, wide with { ThroughTheAir = false });
        Assert.Equal(wide with { ThroughTheAir = false }, world.SunOf(sun));
        world.SetSun(sun, wide);

        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(sun, wide with { DiskSize = 0f })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(sun, wide with { DiskBrightness = -1f })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(sun, wide with { DiskSize = float.NaN })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(sun, wide with { Glare = -0.5f })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(sun, wide with { Shafts = -1f })).Status);
        Assert.Equal(wide, world.SunOf(sun));

        world.SetSun(sun, null);
        Assert.Null(world.SunOf(sun));

        ulong lamp = Spawned(world, "PointLight");
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(lamp, LightSun.Default)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SunOf(lamp)).Status);
    }

    /// <summary>
    /// A directional light is no moon until it is made one, then the moon told, its own color and
    /// through the air or not, laid out as the engine reads it, and no moon again for null; a disk not
    /// wider than nothing, a brightness below nothing or a number that is not one is refused, the moon
    /// as it was, and so is what is no directional light; and a moon is made no sun, nor a sun a moon.
    /// </summary>
    [Fact]
    public void ADirectionalLightIsTheMoonItIsTold()
    {
        Assert.Equal(28, System.Runtime.CompilerServices.Unsafe.SizeOf<MoonLayout>());
        using World world = World.Create();
        ulong moon = Spawned(world, "DirectionalLight");
        Assert.Null(world.MoonOf(moon));

        LightMoon wide = LightMoon.Default with { DiskSize = 2f, DiskBrightness = 0.5f, Color = new(1f, 0.9f, 0.8f) };
        world.SetMoon(moon, wide);
        Assert.Equal(wide, world.MoonOf(moon));
        world.SetMoon(moon, wide with { ThroughTheAir = false });
        Assert.Equal(wide with { ThroughTheAir = false }, world.MoonOf(moon));
        world.SetMoon(moon, wide);

        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(moon, wide with { DiskSize = 0f })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(moon, wide with { DiskBrightness = -1f })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(moon, wide with { DiskSize = float.NaN })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(moon, wide with { Color = new(1f, float.NaN, 1f) })).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetSun(moon, LightSun.Default)).Status);
        Assert.Equal(wide, world.MoonOf(moon));
        Assert.Null(world.SunOf(moon));

        world.SetMoon(moon, null);
        Assert.Null(world.MoonOf(moon));
        world.SetSun(moon, LightSun.Default);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(moon, wide)).Status);

        ulong lamp = Spawned(world, "PointLight");
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.SetMoon(lamp, LightMoon.Default)).Status);
        Assert.Equal(AbyssStatus.InvalidLight, Assert.Throws<AbyssException>(() => world.MoonOf(lamp)).Status);
    }
}
