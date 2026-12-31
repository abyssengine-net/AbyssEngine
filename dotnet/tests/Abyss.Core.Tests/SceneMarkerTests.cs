using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The lights and cameras the editor's Scene panel marks, read across the boundary: every field of
/// a row where the engine wrote it.
/// </summary>
public sealed class SceneMarkerTests
{
    /// <summary>The rows are as big as the engine's.</summary>
    [Fact]
    public void TheRowsAreTheEnginesSize()
    {
        Assert.Equal(120, Unsafe.SizeOf<SceneMarker>());
        Assert.Equal(48, Unsafe.SizeOf<SceneBone>());
        Assert.Equal(48, Unsafe.SizeOf<Lens>());
        Assert.Equal(16, Unsafe.SizeOf<SceneProjection>());
        Assert.Equal(28, Unsafe.SizeOf<OutlineEdge>());
    }

    /// <summary>A world that draws nothing has no camera to project, and asking says so.</summary>
    [Fact]
    public void AWorldThatDrawsNothingHasNoCameraToProject()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        AbyssException refused = Assert.Throws<AbyssException>(
            () => world.SetCameraProjection(new SceneProjection(MathF.PI / 4f, 0.1f, 1000f, 0f)));
        Assert.Equal(AbyssStatus.NoRenderer, refused.Status);
    }

    /// <summary>
    /// A point light, a spot light and a camera, each where it was put and turned as it was, are
    /// marked in the order they were made: the point light's reach and Bevy's white, the spot
    /// light's outer angle, and the camera's perspective, as Bevy makes one.
    /// </summary>
    [Fact]
    public void EachLightAndCameraIsMarkedAsItIs()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.5f);

        ulong bulb = Placed(world, Transform.Identity with { TranslationX = 1f, TranslationY = 2f, TranslationZ = 3f }, "PointLight");
        Write(world, bulb, "PointLight", "range", 7f);
        ulong spot = Placed(world, Transform.Identity with { TranslationY = 5f }, "SpotLight");
        Write(world, spot, "SpotLight", "outer_angle", 0.6f);
        ulong camera = Placed(
            world,
            Transform.Identity with { RotationX = turned.X, RotationY = turned.Y, RotationZ = turned.Z, RotationW = turned.W },
            "Camera3d");

        world.RunBevyFrame();
        SceneMarker[] markers = world.SceneMarkers();

        Assert.Equal(
            [(bulb, MarkerKind.PointLight), (spot, MarkerKind.SpotLight), (camera, MarkerKind.Camera)],
            markers.Select(marker => (marker.Entity, marker.Kind)));

        SceneMarker light = markers[0];
        Assert.Equal(new Vector3(1f, 2f, 3f), light.Position);
        Assert.Equal(7f, light.Range);
        Assert.True(Vector4.Distance(Vector4.One, new Vector4(light.Color.R, light.Color.G, light.Color.B, light.Color.A)) < 1e-5f, $"{light.Color}");
        Assert.Equal(MarkerProjection.Other, light.Projection);

        Assert.Equal(0.6f, markers[1].Angle);
        Assert.Equal(new Vector3(0f, 5f, 0f), markers[1].Position);

        SceneMarker seeing = markers[2];
        Assert.Equal(MarkerProjection.Perspective, seeing.Projection);
        Assert.Equal((MathF.PI / 4f, 0.1f, 1000f), (seeing.Angle, seeing.Near, seeing.Far));
        Assert.True(seeing.Aspect > 0f);
        Assert.True(Quaternion.Dot(turned, seeing.Rotation) > 0.99999f, $"{seeing.Rotation}");
        Assert.Equal(default, seeing.Color);
        Assert.Equal(Vector4.Zero, seeing.Area);
    }

    /// <summary>
    /// A Particle Emitter is marked by the shape its particles come from, its numbers in the shape's
    /// order, its entity's scale beside them, and whether it is drawn flat.
    /// </summary>
    [Fact]
    public void AnEmitterIsMarkedByItsShape()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong emitter = Placed(
            world,
            Transform.Identity with { TranslationX = 1f, ScaleX = 2f, ScaleY = 3f, ScaleZ = 4f },
            "ParticleEmitter");
        ComponentId component = world.ComponentByName("ParticleEmitter")!.Value;
        world.SetChoice(emitter, component, "shape", """{"Circle":{"radius":5.0,"thickness":0.5,"arc":90.0}}""");
        Write(world, emitter, "ParticleEmitter", "flat", true);

        world.RunBevyFrame();
        SceneMarker marked = Assert.Single(world.SceneMarkers());

        Assert.Equal((emitter, MarkerKind.ParticleEmitter, MarkerShape.Circle), (marked.Entity, marked.Kind, marked.Shape));
        Assert.Equal(new Vector4(5f, 0.5f, 90f, 0f), marked.Area);
        Assert.Equal((new Vector3(1f, 0f, 0f), new Vector3(2f, 3f, 4f)), (marked.Position, marked.Scale));
        Assert.True(marked.Flat);
    }

    /// <summary>More lights than fit in the first answer are all marked, in the order they were made.</summary>
    [Fact]
    public void ManyLightsAreAllMarked()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong[] made = [.. Enumerable.Range(0, 40).Select(each => Placed(world, Transform.Identity with { TranslationX = each }, "PointLight"))];

        world.RunBevyFrame();
        SceneMarker[] markers = world.SceneMarkers();

        Assert.Equal(made, markers.Select(marker => marker.Entity));
        Assert.Equal(39f, markers[^1].Position.X);
    }

    private static ulong Placed(World world, Transform transform, string component)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = transform;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        Assert.True(world.AddComponent(entity, world.ComponentByName(component)!.Value));
        return entity;
    }

    private static void Write(World world, ulong entity, string component, string field, float value)
    {
        ComponentLayout layout = world.LayoutOf(component);
        world.WriteComponent(entity, layout.Id, layout[field].Offset, BitConverter.GetBytes(value));
    }

    private static void Write(World world, ulong entity, string component, string field, bool value)
    {
        ComponentLayout layout = world.LayoutOf(component);
        world.WriteComponent(entity, layout.Id, layout[field].Offset, [value ? (byte)1 : (byte)0]);
    }
}
