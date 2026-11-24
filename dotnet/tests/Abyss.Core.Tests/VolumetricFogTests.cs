using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's volumetric fog: a 3D camera given it and a box of fog made, each read back as told,
/// changed and taken away; what is out of its ranges, a camera that is no 3D one and an entity that
/// is gone, refused.
/// </summary>
public sealed class VolumetricFogTests
{
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>
    /// A 3D camera starts with none; given fog it has it, its color read back as given; changed and
    /// cleared it follows; and a fog out of its ranges, a 2D camera and an entity that is no camera
    /// are refused, its fog left as it was.
    /// </summary>
    [Fact]
    public void A3DCameraIsGivenVolumetricFogAsItIsTold()
    {
        using World world = World.Create();
        ulong camera = Spawned(world);
        Assert.True(world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value));
        Assert.Null(world.VolumetricFogOf(camera));

        CameraVolumetricFog thick = CameraVolumetricFog.Default with { AmbientColor = new Vector4(0.6f, 0.7f, 0.8f, 1f), AmbientIntensity = 0.25f, Jitter = 0.5f, StepCount = 96 };
        world.SetVolumetricFog(camera, thick);
        CameraVolumetricFog told = world.VolumetricFogOf(camera)!.Value;
        Assert.Equal((0.25f, 0.5f, 96u), (told.AmbientIntensity, told.Jitter, told.StepCount));
        Assert.True(Vector4.Distance(thick.AmbientColor, told.AmbientColor) < 1e-4f, $"{told.AmbientColor}");

        world.SetVolumetricFog(camera, thick with { StepCount = 32 });
        Assert.Equal(32u, world.VolumetricFogOf(camera)!.Value.StepCount);

        foreach (CameraVolumetricFog nothing in new[] { thick with { StepCount = 0 }, thick with { StepCount = CameraVolumetricFog.MostSteps + 1 }, thick with { Jitter = -1f }, thick with { AmbientIntensity = float.NaN } })
        {
            Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetVolumetricFog(camera, nothing)).Status);
        }

        Assert.Equal(32u, world.VolumetricFogOf(camera)!.Value.StepCount);
        world.SetVolumetricFog(camera, null);
        Assert.Null(world.VolumetricFogOf(camera));

        ulong flat = Spawned(world);
        Assert.True(world.AddComponent(flat, world.ComponentByName("Camera2d")!.Value));
        Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetVolumetricFog(flat, thick)).Status);
        ulong plain = Spawned(world);
        Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.VolumetricFogOf(plain)).Status);
    }

    /// <summary>
    /// An entity is made a box of fog, read back as given, changed and taken away; a box out of its
    /// ranges is refused, and an entity that is gone.
    /// </summary>
    [Fact]
    public void AnEntityIsMadeABoxOfFogAsItIsTold()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        Assert.Null(world.FogVolumeOf(entity));

        FogVolume mist = FogVolume.Default with { Color = new Vector4(0.9f, 0.9f, 1f, 1f), Density = 0.4f, ScatteringAsymmetry = 0.8f, LightTint = new Vector4(1f, 0.85f, 0.7f, 1f), LightIntensity = 2f };
        world.SetFogVolume(entity, mist);
        FogVolume told = world.FogVolumeOf(entity)!.Value;
        Assert.Equal((0.4f, 0.3f, 0.3f, 0.8f, 2f), (told.Density, told.Absorption, told.Scattering, told.ScatteringAsymmetry, told.LightIntensity));
        Assert.True(Vector4.Distance(mist.Color, told.Color) < 1e-4f, $"{told.Color}");
        Assert.True(Vector4.Distance(mist.LightTint, told.LightTint) < 1e-4f, $"{told.LightTint}");

        foreach (FogVolume nothing in new[] { mist with { Density = -1f }, mist with { Absorption = 1.5f }, mist with { Scattering = -0.1f }, mist with { ScatteringAsymmetry = 1f }, mist with { LightIntensity = float.PositiveInfinity } })
        {
            Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetFogVolume(entity, nothing)).Status);
        }

        Assert.Equal(0.4f, world.FogVolumeOf(entity)!.Value.Density);
        world.SetFogVolume(entity, null);
        Assert.Null(world.FogVolumeOf(entity));

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(entity);
        world.Apply(commands);
        Assert.Equal(AbyssStatus.EntityNotFound, Assert.Throws<AbyssException>(() => world.SetFogVolume(entity, mist)).Status);
        Assert.Equal(AbyssStatus.EntityNotFound, Assert.Throws<AbyssException>(() => world.FogVolumeOf(entity)).Status);
    }
}
