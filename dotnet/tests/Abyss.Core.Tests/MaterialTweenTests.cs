using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A material's values tweened, set and read by their keys - a game shader's and Bevy's own surface's - the material
/// itself changed and its spec as it was asked for; a tween of one awaited from a flow and started from a system's
/// commands; what no tween moves refused; and Play's snapshot putting back what the game did to a material.
/// </summary>
/// <remarks>Bevy's clock moves as the real one does here, so a tween is waited for rather than stepped through.</remarks>
public sealed class MaterialTweenTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            @color tint: vec4<f32>,
            @default(2) speed: f32,
            @default(3) steps: i32,
            from_world: mat4x4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.tint;
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-material-tweens-" + Guid.NewGuid().ToString("N"));
    private readonly List<World> _worlds = [];

    public MaterialTweenTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
        File.WriteAllText(Path.Combine(_root, "shaders", "glow.wgsl"), Glow);
    }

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

    private World Create()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>Runs frames until <paramref name="done"/>, or long enough that it never will.</summary>
    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.StepAsync(1f / 60f);
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never came about");
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-4f;

    /// <summary>
    /// Bevy's own surface's values are set and read by <c>Shaders.Standard</c>'s keys, and tweened to where they go, the
    /// material as it is drawn changed while its spec, which a file saves, stays as it was asked for.
    /// </summary>
    [Fact]
    public void AStandardMaterialsValuesAreSetAndTweenedByTheirKeys()
    {
        World world = Create();
        MaterialId surface = world.CreateMaterial(MaterialSpec.Default);

        world.Set(surface, Shaders.Standard.Metallic, 0f);
        world.Set(surface, Shaders.Standard.Tiling, new Vector2(4f, 2f));
        world.Set(surface, Shaders.Standard.Offset, new Vector2(0.5f, 0.25f));
        Assert.Equal(new Vector2(4f, 2f), world.Get(surface, Shaders.Standard.Tiling));
        Assert.Equal(new Vector2(0.5f, 0.25f), world.Get(surface, Shaders.Standard.Offset));

        TweenId shine = world.Tween(surface, Shaders.Standard.Metallic, to: 1f, seconds: 0.1f, ease: Ease.Linear);
        TweenId fade = world.Tween(surface, Shaders.Standard.Color, to: new Vector4(1f, 0f, 0f, 0f), seconds: 0.1f);
        Until(world, () => world.StateOf(shine) == TweenState.Done && world.StateOf(fade) == TweenState.Done);

        Assert.True(Near(1f, world.Get(surface, Shaders.Standard.Metallic)));
        Assert.Equal(new Vector4(1f, 0f, 0f, 0f), world.Get(surface, Shaders.Standard.Color));
        Assert.Equal(MaterialSpec.Default.Metallic, world.SpecOf(surface).Metallic);
        Assert.Throws<AbyssException>(() => world.Set(surface, ShaderParameter<float>.Of("speed"), 1f));
    }

    /// <summary>
    /// A game shader's values are tweened by their keys: a number, and a whole number through the numbers between,
    /// rounded; a matrix is refused, as is a key of another shader's; and every tween of a material is stopped at once.
    /// </summary>
    [Fact]
    public void AShadersValuesAreTweened()
    {
        World world = Create();
        MaterialId glow = world.CreateMaterial(world.LoadShader("glow.wgsl"));
        var speed = ShaderParameter<float>.Of("speed");
        var steps = ShaderParameter<int>.Of("steps");

        TweenId faster = world.Tween(glow, speed, to: 6f, seconds: 0.1f, ease: Ease.Linear);
        TweenId more = world.Tween(glow, steps, to: 10, seconds: 0.1f, ease: Ease.Linear, from: 0);
        Until(world, () => world.StateOf(faster) == TweenState.Done && world.StateOf(more) == TweenState.Done);
        Assert.Equal(6f, world.Get(glow, speed));
        Assert.Equal(10, world.Get(glow, steps));

        Assert.Throws<NotSupportedException>(() => world.Tween(glow, ShaderParameter<Matrix4x4>.Of("from_world"), Matrix4x4.Identity, 1f));
        Assert.Throws<AbyssException>(() => world.Tween(glow, Shaders.Standard.Metallic, 1f, 1f));

        world.Tween(glow, speed, to: 1f, seconds: 30f);
        world.Tween(glow, steps, to: 1, seconds: 30f);
        Assert.Equal(2, world.StopTweens(glow));
        Assert.Equal(0, world.StopTweens(glow));
    }

    /// <summary>A flow awaits a material's tween: true once it got there, false once another took its place.</summary>
    [Fact]
    public void AFlowAwaitsAMaterialsTween()
    {
        World world = Create();
        MaterialId surface = world.CreateMaterial(MaterialSpec.Default);
        using var schedule = new Schedule(world);
        var ended = new List<bool>();

        schedule.AddFlow("Shine", async flow =>
        {
            ended.Add(await flow.Tween(surface, Shaders.Standard.Roughness, to: 0.1f, seconds: 0.05f));
            ValueTask<bool> slow = flow.Tween(surface, Shaders.Standard.Roughness, to: 1f, seconds: 30f);
            flow.World.Tween(surface, Shaders.Standard.Roughness, to: 0.5f, seconds: 0.05f);
            ended.Add(await slow);
        });
        schedule.Started();

        Until(world, () => ended.Count == 2);
        Assert.Equal([true, false], ended);
    }

    /// <summary>A system starts a material's tween through its commands once it says it animates.</summary>
    [Fact]
    public void ASystemTweensAMaterialThroughItsCommands()
    {
        World world = Create();
        MaterialId surface = world.CreateMaterial(MaterialSpec.Default);
        using var schedule = new Schedule(world);
        bool started = false;
        schedule.Add("Polish", [world.Transform().Read()], context =>
        {
            if (!started)
            {
                context.Commands.Tween(surface, Shaders.Standard.Reflectance, to: 0.9f, seconds: 0.05f, from: 0.1f);
                started = true;
            }
        }, structural: StructuralAccess.None.AndAnimate);

        Until(world, () =>
        {
            schedule.Run(1f / 60f);
            return started && Near(0.9f, world.Get(surface, Shaders.Standard.Reflectance));
        });
    }

    /// <summary>
    /// Play's snapshot puts back what the game did to a material - a value set, a tween stopped - where a snapshot of
    /// the entities alone, an undo's, leaves the material as it is.
    /// </summary>
    [Fact]
    public void PlaysSnapshotPutsBackWhatTheGameDidToAMaterial()
    {
        World world = Create();
        MaterialId surface = world.CreateMaterial(MaterialSpec.Default);
        world.Set(surface, Shaders.Standard.Metallic, 0.25f);

        using (WorldSnapshot played = world.SnapshotForPlay())
        {
            world.Set(surface, Shaders.Standard.Metallic, 1f);
            TweenId tween = world.Tween(surface, Shaders.Standard.Roughness, to: 1f, seconds: 30f, from: 0.9f);
            world.RunBevyFrame();
            played.Restore();

            Assert.Equal(0.25f, world.Get(surface, Shaders.Standard.Metallic));
            Assert.Equal(TweenState.Stopped, world.StateOf(tween));
        }

        using (WorldSnapshot undo = world.Snapshot())
        {
            world.Set(surface, Shaders.Standard.Metallic, 0.75f);
            undo.Restore();
            Assert.Equal(0.75f, world.Get(surface, Shaders.Standard.Metallic));
        }
    }
}
