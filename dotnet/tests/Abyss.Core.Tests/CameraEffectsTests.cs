using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's camera given a sky, a bloom and a depth of field: each read back as told and taken away
/// again, each laid out as the engine's, and what cannot be drawn refused, left as it was.
/// </summary>
public sealed class CameraEffectsTests
{
    private static ulong Camera(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(entity, world.ComponentByName("Camera3d")!.Value));
        return entity;
    }

    private static ulong Plain(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        world.Apply(commands);
        return batch.Entities[0];
    }

    /// <summary>Each crosses as the engine lays it out.</summary>
    [Fact]
    public void EachIsLaidOutAsTheEngines()
    {
        Assert.Equal(76, Unsafe.SizeOf<CameraSky>());
        Assert.Equal(72, Unsafe.SizeOf<CameraClouds>());
        Assert.Equal(24, Unsafe.SizeOf<SkyboxLayout>());
        Assert.Equal(40, Unsafe.SizeOf<CameraBloom>());
        Assert.Equal(24, Unsafe.SizeOf<CameraDepthOfField>());
    }

    /// <summary>
    /// A camera starts with no clouds; given some it has them, read back as given; taken away it has
    /// none; and clouds that cannot be drawn, and an entity that is no camera, are refused, the
    /// clouds left as they were.
    /// </summary>
    [Fact]
    public void AGamesCameraHasTheCloudsItIsGiven()
    {
        using World world = World.Create();
        ulong camera = Camera(world);
        Assert.Null(world.CloudsOf(camera));

        CameraClouds morning = CameraClouds.Default with { Coverage = 0.3f, Bottom = 1200f, Top = 2500f, Wind = new Vector2(12f, 0f), ShadowStrength = 0.35f, Quality = CloudQuality.High };
        world.SetClouds(camera, morning);
        Assert.Equal(morning, world.CloudsOf(camera));

        CameraClouds[] refused =
        [
            morning with { Coverage = 1.5f },
            morning with { Density = 0f },
            morning with { ShadowStrength = 1.2f },
            morning with { Top = 1000f },
            morning with { Top = 200_000f },
            morning with { Quality = (CloudQuality)3 },
            morning with { Wind = new Vector2(float.NaN, 0f) },
        ];
        foreach (CameraClouds nothing in refused)
        {
            Assert.Equal(AbyssStatus.InvalidClouds, Assert.Throws<AbyssException>(() => world.SetClouds(camera, nothing)).Status);
        }

        Assert.Equal(morning, world.CloudsOf(camera));
        world.SetClouds(camera, null);
        Assert.Null(world.CloudsOf(camera));

        ulong plain = Plain(world);
        Assert.Equal(AbyssStatus.InvalidClouds, Assert.Throws<AbyssException>(() => world.CloudsOf(plain)).Status);
        Assert.Equal(AbyssStatus.InvalidClouds, Assert.Throws<AbyssException>(() => world.SetClouds(plain, morning)).Status);
    }

    /// <summary>
    /// A camera starts with no sky; given one it has it, its colors and glow read back as given;
    /// taken away it has none; and a sky that cannot be drawn, and an entity that is no camera, are
    /// refused, the sky left as it was.
    /// </summary>
    [Fact]
    public void AGamesCameraHasTheSkyItIsGiven()
    {
        using World world = World.Create();
        ulong camera = Camera(world);
        Assert.Null(world.SkyOf(camera));

        CameraSky day = CameraSky.Gradient(new Vector3(0.3f, 0.5f, 0.9f), new Vector3(0.7f, 0.8f, 0.95f), new Vector3(0.2f, 0.25f, 0.3f), 50f)
            with { SunColor = new Vector4(1f, 0.85f, 0.6f, 0.4f), SunExponent = 12f, Night = new Vector3(0.2f, 0.25f, 0.35f), Stars = 1.5f };
        world.SetSky(camera, day);
        AssertNear(day, world.SkyOf(camera));

        foreach (CameraSky nothing in new[] { day with { HorizonReach = 0.5f }, day with { HorizonReach = 91f }, day with { SunExponent = 0.5f }, day with { Top = new Vector3(float.NaN, 0f, 0f) }, day with { Night = new Vector3(0.1f, float.PositiveInfinity, 0.1f) }, day with { Stars = -1f } })
        {
            Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SetSky(camera, nothing)).Status);
        }

        AssertNear(day, world.SkyOf(camera));
        world.SetSky(camera, null);
        Assert.Null(world.SkyOf(camera));

        ulong plain = Plain(world);
        Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SkyOf(plain)).Status);
        Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SetSky(plain, day)).Status);
    }

    /// <summary>
    /// A camera starts with no skybox; given one it has it, read back as given, a clear day's
    /// brightness, no turn and lighting the scene where nothing says, and whether it lights it read
    /// back as told; taken away it has none; and a flat image's id, a brightness or a light below
    /// none, a number that is not one and an entity that is no camera are refused, the skybox left as
    /// it was.
    /// </summary>
    [Fact]
    public void AGamesCameraHasTheSkyboxItIsGiven()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.GetTempPath()) });
        ulong camera = Camera(world);
        Assert.Null(world.SkyboxOf(camera));

        ImageId cube = world.LoadCubemap("skies/day.png");
        var day = new CameraSkybox(cube, 800f, 45f, LightsScene: false, LightIntensity: 600f);
        world.SetSkybox(camera, day);
        Assert.Equal(day, world.SkyboxOf(camera));
        Assert.Equal(new CameraSkybox(cube, 1000f, 0f, true, 900f), new CameraSkybox(cube));
        world.SetSkybox(camera, day with { LightsScene = true });
        Assert.Equal(day with { LightsScene = true }, world.SkyboxOf(camera));
        world.SetSkybox(camera, day);

        ImageId flat = world.LoadImage("skies/day.png");
        Assert.NotEqual(cube, flat);
        foreach (CameraSkybox nothing in new[] { day with { Image = flat }, day with { Brightness = -1f }, day with { Turn = float.NaN }, day with { LightIntensity = -1f } })
        {
            Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SetSkybox(camera, nothing)).Status);
        }

        Assert.Equal(day, world.SkyboxOf(camera));
        world.SetSkybox(camera, null);
        Assert.Null(world.SkyboxOf(camera));

        ulong plain = Plain(world);
        Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SkyboxOf(plain)).Status);
        Assert.Equal(AbyssStatus.InvalidSky, Assert.Throws<AbyssException>(() => world.SetSkybox(plain, day)).Status);
    }

    /// <summary>
    /// A camera starts with no bloom; given one it has it, read back as given, and draws in HDR;
    /// taken away it has none; and a bloom that cannot be drawn, and an entity that is no camera, are
    /// refused, the bloom left as it was.
    /// </summary>
    [Fact]
    public void AGamesCameraBloomsAsItIsTold()
    {
        using World world = World.Create();
        ulong camera = Camera(world);
        Assert.Null(world.BloomOf(camera));

        CameraBloom glow = CameraBloom.OldSchool with { Threshold = 1f, Intensity = 0.2f };
        world.SetBloom(camera, glow);
        Assert.Equal(glow, world.BloomOf(camera));
        Assert.Contains(world.ComponentByName("Hdr")!.Value, world.ComponentsOf(camera));

        world.SetBloom(camera, CameraBloom.Anamorphic);
        Assert.Equal(CameraBloom.Anamorphic, world.BloomOf(camera));

        foreach (CameraBloom nothing in new[] { glow with { Intensity = -1f }, glow with { HighPassFrequency = 2f }, glow with { Composite = (BloomComposite)5 }, glow with { MaxMipDimension = 0 }, glow with { Scale = Vector2.Zero }, glow with { Threshold = float.NaN } })
        {
            Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.SetBloom(camera, nothing)).Status);
        }

        Assert.Equal(CameraBloom.Anamorphic, world.BloomOf(camera));
        world.SetBloom(camera, null);
        Assert.Null(world.BloomOf(camera));

        ulong plain = Plain(world);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.BloomOf(plain)).Status);
    }

    /// <summary>
    /// A camera starts with no depth of field; focused it has it, read back as told, the sky as far
    /// as infinity; taken away it has none; and a depth of field that cannot be drawn, and an entity
    /// that is no camera, are refused, the depth of field left as it was.
    /// </summary>
    [Fact]
    public void AGamesCameraFocusesAsItIsTold()
    {
        using World world = World.Create();
        ulong camera = Camera(world);
        Assert.Null(world.DepthOfFieldOf(camera));

        CameraDepthOfField near = CameraDepthOfField.Focused(4f, 2.8f, DepthOfFieldMode.Bokeh);
        world.SetDepthOfField(camera, near);
        Assert.Equal(near, world.DepthOfFieldOf(camera));
        Assert.True(float.IsPositiveInfinity(world.DepthOfFieldOf(camera)!.Value.MaxDepth));

        CameraDepthOfField far = near with { FocalDistance = 60f, Mode = DepthOfFieldMode.Gaussian, MaxDepth = 300f };
        world.SetDepthOfField(camera, far);
        Assert.Equal(far, world.DepthOfFieldOf(camera));

        foreach (CameraDepthOfField nothing in new[] { far with { FocalDistance = 0f }, far with { ApertureFStops = -1f }, far with { Mode = (DepthOfFieldMode)3 }, far with { MaxCircleOfConfusionDiameter = -2f }, far with { SensorHeight = float.NaN } })
        {
            Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.SetDepthOfField(camera, nothing)).Status);
        }

        Assert.Equal(far, world.DepthOfFieldOf(camera));
        world.SetDepthOfField(camera, null);
        Assert.Null(world.DepthOfFieldOf(camera));

        ulong plain = Plain(world);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.SetDepthOfField(plain, near)).Status);
    }

    private static void AssertNear(CameraSky wanted, CameraSky? got)
    {
        Assert.NotNull(got);
        CameraSky sky = got.Value;
        float[] want = [.. Numbers(wanted)];
        float[] have = [.. Numbers(sky)];
        for (int i = 0; i < want.Length; i++)
        {
            Assert.Equal(want[i], have[i], 4);
        }
    }

    private static IEnumerable<float> Numbers(CameraSky sky) =>
        [sky.Top.X, sky.Top.Y, sky.Top.Z, sky.Horizon.X, sky.Horizon.Y, sky.Horizon.Z, sky.Bottom.X, sky.Bottom.Y, sky.Bottom.Z,
         sky.SunColor.X, sky.SunColor.Y, sky.SunColor.Z, sky.SunColor.W, sky.SunExponent, sky.HorizonReach, sky.Night.X, sky.Night.Y, sky.Night.Z, sky.Stars];
}
