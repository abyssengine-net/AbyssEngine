using System.Numerics;
using System.Runtime.InteropServices;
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

        CameraVolumetricFog thick = CameraVolumetricFog.Default with { AmbientColor = new Color(0.6f, 0.7f, 0.8f), AmbientIntensity = 0.25f, Jitter = 0.5f, StepCount = 96 };
        world.SetVolumetricFog(camera, thick);
        CameraVolumetricFog told = world.VolumetricFogOf(camera)!.Value;
        Assert.Equal((0.25f, 0.5f, 96u), (told.AmbientIntensity, told.Jitter, told.StepCount));
        Assert.True(Vector4.Distance(Numbers(thick.AmbientColor), Numbers(told.AmbientColor)) < 1e-4f, $"{told.AmbientColor}");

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

    /// <summary>A box of fog is the seventy-two bytes the engine reads, its texture's offset and its texture last.</summary>
    [Fact]
    public void ABoxOfFogIsTheSizeTheAbiNames()
    {
        Assert.Equal(72, Marshal.SizeOf<FogVolume>());

        FogVolume volume = default(FogVolume) with { DensityTextureOffset = new Vector3(1f, 2f, 3f), DensityTexture = new ImageId(0x0102030405060708) };
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref volume, 1));
        Assert.Equal((1f, 2f, 3f), (BitConverter.ToSingle(bytes[52..]), BitConverter.ToSingle(bytes[56..]), BitConverter.ToSingle(bytes[60..])));
        Assert.Equal(0x0102030405060708ul, BitConverter.ToUInt64(bytes[64..]));
    }

    /// <summary>
    /// A box of fog takes its density from a 3D texture by the id loading one gives, and reads it back with its
    /// offset; a flat image's id is refused, and none takes it away. A 3D texture is never loaded as a flat image.
    /// </summary>
    [Fact]
    public void ABoxOfFogTakesItsDensityFromA3DTexture()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-fog-texture-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "assets", "volumes"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(root, "assets", "volumes", "smoke.png"));
            var volume = new ImportSettings(default, default, default, default, TextureType: ImportTextureType.SingleChannel, Shape: ImportShape.Volume, Columns: 4, Rows: 4);
            string artifact = Path.Combine(root, "smoke.ktx2");
            TextureImporter.Import(Path.Combine(root, "assets", "volumes", "smoke.png"), volume, artifact);

            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(root, "assets")) });
            ImageId flat = world.LoadImage("volumes/smoke.png");
            world.UseImported("volumes/smoke.png", artifact, volume);
            ImageId smoke = world.LoadVolume("volumes/smoke.png");
            Assert.Equal(AssetState.Loaded, world.StateOf(smoke));
            Assert.NotEqual(smoke, flat);
            Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => world.LoadImage("volumes/smoke.png")).Status);

            ulong entity = Spawned(world);
            FogVolume drifting = FogVolume.Default with { DensityTexture = smoke, DensityTextureOffset = new Vector3(0.25f, 0f, 0.5f) };
            world.SetFogVolume(entity, drifting);
            Assert.Equal((smoke, new Vector3(0.25f, 0f, 0.5f)), (world.FogVolumeOf(entity)!.Value.DensityTexture, world.FogVolumeOf(entity)!.Value.DensityTextureOffset));

            Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetFogVolume(entity, drifting with { DensityTexture = flat })).Status);
            world.SetFogVolume(entity, FogVolume.Default);
            Assert.Equal(default, world.FogVolumeOf(entity)!.Value.DensityTexture);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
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

        FogVolume mist = FogVolume.Default with { Color = new Color(0.9f, 0.9f, 1f), Density = 0.4f, ScatteringAsymmetry = 0.8f, LightTint = new Color(1f, 0.85f, 0.7f), LightIntensity = 2f };
        world.SetFogVolume(entity, mist);
        FogVolume told = world.FogVolumeOf(entity)!.Value;
        Assert.Equal((0.4f, 0.3f, 0.3f, 0.8f, 2f), (told.Density, told.Absorption, told.Scattering, told.ScatteringAsymmetry, told.LightIntensity));
        Assert.True(Vector4.Distance(Numbers(mist.Color), Numbers(told.Color)) < 1e-4f, $"{told.Color}");
        Assert.True(Vector4.Distance(Numbers(mist.LightTint), Numbers(told.LightTint)) < 1e-4f, $"{told.LightTint}");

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

    private static Vector4 Numbers(Color color) => new(color.R, color.G, color.B, color.A);
}
