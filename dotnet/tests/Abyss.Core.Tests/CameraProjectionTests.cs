using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's camera told how it projects and how it is fogged: its field of view in degrees, its near
/// and far planes, orthographic for a field of view of zero, and its fog, read back as told; an entity
/// that is no camera, a projection that projects nothing and a fog that fogs nothing, refused.
/// </summary>
public sealed class CameraProjectionTests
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
    /// A 3D camera starts at Bevy's 45 degrees; told 70 with planes of its own it projects so, and
    /// told orthographic it is, its view across kept.
    /// </summary>
    [Fact]
    public void AGamesCameraProjectsAsItIsTold()
    {
        using World world = World.Create();
        ulong camera = Spawned(world);
        Assert.True(world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value));

        Assert.Equal(45f, world.ProjectionOf(camera).FieldOfViewDegrees, 3);

        world.SetProjection(camera, SceneProjection.Perspective(70f, 0.05f, 600f));
        SceneProjection told = world.ProjectionOf(camera);
        Assert.Equal(70f, told.FieldOfViewDegrees, 3);
        Assert.Equal((0.05f, 600f, 0f), (told.Near, told.Far, told.Across));

        var flat = new SceneProjection(0f, -10f, 10f, 20f);
        world.SetProjection(camera, flat);
        Assert.Equal(flat, world.ProjectionOf(camera));
    }

    /// <summary>
    /// A camera starts with no fog; fogged linearly, exponentially and squared it is fogged so, its
    /// colors and glow read back as given; cleared, it has none; and fogs that fog nothing, and an
    /// entity that is no camera, are refused, the fog left as it was.
    /// </summary>
    [Fact]
    public void AGamesCameraIsFoggedAsItIsTold()
    {
        using World world = World.Create();
        ulong camera = Spawned(world);
        world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value);
        Assert.Null(world.FogOf(camera));

        var sky = new Color(0.55f, 0.74f, 0.96f);
        CameraFog edge = CameraFog.Linear(sky, 96f, 128f) with { SunColor = new Color(1f, 0.9f, 0.7f, 0.5f), SunExponent = 20f };
        world.SetFog(camera, edge);
        AssertNear(edge, world.FogOf(camera));

        CameraFog water = CameraFog.Exponential(new Color(0.1f, 0.25f, 0.45f), 0.08f, squared: true);
        world.SetFog(camera, water);
        AssertNear(water, world.FogOf(camera));
        world.SetFog(camera, CameraFog.Exponential(sky, 0.01f));
        Assert.Equal(FogFalloff.Exponential, world.FogOf(camera)!.Value.Falloff);

        foreach (CameraFog nothing in new[] { CameraFog.Linear(sky, 50f, 50f), CameraFog.Linear(sky, -1f, 5f), CameraFog.Exponential(sky, 0f), CameraFog.Linear(sky, float.NaN, 5f), edge with { Falloff = (FogFalloff)7 } })
        {
            Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetFog(camera, nothing)).Status);
        }

        Assert.Equal(FogFalloff.Exponential, world.FogOf(camera)!.Value.Falloff);
        world.SetFog(camera, null);
        Assert.Null(world.FogOf(camera));

        ulong plain = Spawned(world);
        Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.FogOf(plain)).Status);
        Assert.Equal(AbyssStatus.InvalidFog, Assert.Throws<AbyssException>(() => world.SetFog(plain, edge)).Status);
    }

    // A fog read back as given, its colors to within what a round trip through Bevy's color leaves.
    private static void AssertNear(CameraFog wanted, CameraFog? got)
    {
        Assert.NotNull(got);
        CameraFog fog = got.Value;
        Assert.Equal((wanted.Falloff, wanted.Start, wanted.End, wanted.Density, wanted.SunExponent), (fog.Falloff, fog.Start, fog.End, fog.Density, fog.SunExponent));
        Assert.True(System.Numerics.Vector4.Distance(Numbers(wanted.Color), Numbers(fog.Color)) < 1e-4f, $"{fog.Color}");
        Assert.True(System.Numerics.Vector4.Distance(Numbers(wanted.SunColor), Numbers(fog.SunColor)) < 1e-4f, $"{fog.SunColor}");

        static System.Numerics.Vector4 Numbers(Color color) => new(color.R, color.G, color.B, color.A);
    }

    /// <summary>
    /// An entity with no projection is no camera, told or asked; a field of view of 180 degrees, a
    /// near plane at the camera and a far plane before the near one project nothing.
    /// </summary>
    [Fact]
    public void WhatIsNoCameraOrProjectsNothingIsRefused()
    {
        using World world = World.Create();
        ulong plain = Spawned(world);
        Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.ProjectionOf(plain)).Status);
        Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.SetProjection(plain, SceneProjection.Perspective(60f))).Status);

        ulong camera = Spawned(world);
        world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value);
        foreach (SceneProjection nothing in new[] { SceneProjection.Perspective(180f), SceneProjection.Perspective(60f, 0f), SceneProjection.Perspective(60f, 5f, 1f) })
        {
            Assert.Equal(AbyssStatus.InvalidProjection, Assert.Throws<AbyssException>(() => world.SetProjection(camera, nothing)).Status);
        }

        Assert.Equal(45f, world.ProjectionOf(camera).FieldOfViewDegrees, 3);
    }
}
