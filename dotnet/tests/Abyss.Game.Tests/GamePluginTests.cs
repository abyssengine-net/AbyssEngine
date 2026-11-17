using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Game.Tests;

/// <summary>
/// A game that brings its own Rust plugin, seen from the game's C#.
/// </summary>
/// <remarks>
/// <para>
/// The plugin is the sample's, in its <c>rust</c> folder: an <c>Orbit</c> component and the system
/// that moves what carries it round a circle. The build links its crate into the game's library
/// with the engine, and this project's file names the sample's folder as its game's — so this
/// process loads that library in place of the engine's, and every world it makes has the plugin
/// installed. The component is the crate's, <c>abyss_sample_orbit</c>; the library is the game's,
/// <c>abyss_game_abyss_orbit</c>. Nothing here declares <c>Orbit</c>: it is
/// found by name, described, added, written, moved by Rust and kept in a scene the way Bevy's own
/// light is, which is the claim that a plugin's components "then need nothing further".
/// </para>
/// </remarks>
public sealed class GamePluginTests
{
    private const float QuarterTurnASecond = MathF.PI / 2f;

    /// <summary>The library loaded is the game's, and it is the engine as well.</summary>
    [Fact]
    public void TheGamesLibraryIsTheOneLoaded()
    {
        Assert.Equal("abyss_game_abyss_orbit", AbyssLibrary.Name);
        Assert.Equal("abyss_game_abyss_orbit", AppContext.GetData(AbyssLibrary.Option));

        // Making a world checks the library's ABI against the bindings', so this is the engine's
        // whole boundary answering from the game's library.
        using var world = World.Create();
        Assert.Equal(AbyssFfi.ExpectedAbiVersion, AbyssFfi.abyss_abi_version());

        // And the engine's own, which is copied beside the game's, is not loaded at all. Asked of
        // the process where the platform can list what it loaded.
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            List<string> loaded = [.. System.Diagnostics.Process.GetCurrentProcess().Modules
                .Cast<System.Diagnostics.ProcessModule>()
                .Select(module => Path.GetFileNameWithoutExtension(module.FileName))];

            Assert.Contains(loaded, name => name.EndsWith("abyss_game_abyss_orbit", StringComparison.Ordinal));
            Assert.DoesNotContain(loaded, name => name.EndsWith("abyss_ffi", StringComparison.Ordinal));
        }
    }

    /// <summary>The plugin's component is described by name, and offered to be added.</summary>
    [Fact]
    public void ThePluginsComponentIsDescribedByName()
    {
        using var world = World.Create();
        ComponentLayout orbit = world.LayoutOf("Orbit");

        Assert.Equal(FieldKind.F32, orbit["radius"].Kind);
        Assert.Equal(FieldKind.F32, orbit["speed"].Kind);
        Assert.Equal(FieldKind.F32, orbit["angle"].Kind);
        Assert.Equal(ComponentTraits.Rust | ComponentTraits.CanBeAdded, world.TraitsOf(orbit.Id));

        // Under the crate it comes from, as Bevy's light is under bevy_light.
        Assert.Contains(new AddableComponent("Orbit", "abyss_sample_orbit"), world.AddableComponents());
    }

    /// <summary>
    /// Added from C#, it brings the transform it requires; written from C#, the plugin's system
    /// moves the entity on Bevy's frames.
    /// </summary>
    [Fact]
    public void ThePluginsSystemMovesWhatCSharpGaveItsComponent()
    {
        using var world = World.Create();
        ulong entity = Spawned(world);
        ComponentLayout orbit = world.LayoutOf("Orbit");

        Assert.True(world.AddComponent(entity, orbit.Id));
        Assert.Equal(1f, Read(world, entity, orbit, "radius"));

        world.WriteComponent(entity, orbit.Id, orbit["radius"].Offset, BitConverter.GetBytes(2f));
        world.WriteComponent(entity, orbit.Id, orbit["speed"].Offset, BitConverter.GetBytes(QuarterTurnASecond));

        // A world with no clock steps a sixtieth of a second a frame, so this is one second: a
        // quarter of the way round, from +X to +Z.
        for (int frame = 0; frame < 60; frame++)
        {
            Assert.True(world.RunBevyFrame());
        }

        Transform moved = TransformOf(world, entity);
        Assert.Equal(0f, moved.TranslationX, 0.001f);
        Assert.Equal(2f, moved.TranslationZ, 0.001f);
        Assert.Equal(QuarterTurnASecond, Read(world, entity, orbit, "angle"), 0.001f);
    }

    /// <summary>A scene keeps the plugin's component, and a load puts it back as it was.</summary>
    [Fact]
    public void ASceneKeepsThePluginsComponent()
    {
        SceneDocument document;

        using (World source = World.Create())
        {
            ulong entity = Spawned(source);
            ComponentLayout orbit = source.LayoutOf("Orbit");

            Assert.True(source.AddComponent(entity, orbit.Id));
            source.WriteComponent(entity, orbit.Id, orbit["radius"].Offset, BitConverter.GetBytes(3.5f));
            source.WriteComponent(entity, orbit.Id, orbit["angle"].Offset, BitConverter.GetBytes(1.25f));

            SceneCapture captured = SceneFile.Capture(source, [entity]);
            Assert.Empty(captured.Notes);
            document = SceneJson.Parse(SceneJson.ToJson(captured.Document));
        }

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, document);
        ulong arrived = Assert.Single(load.Entities);
        ComponentLayout kept = target.LayoutOf("Orbit");

        Assert.Empty(load.Notes);
        Assert.Equal(3.5f, Read(target, arrived, kept, "radius"));
        Assert.Equal(1.25f, Read(target, arrived, kept, "angle"));
        Assert.Equal(1f, Read(target, arrived, kept, "speed"));
    }

    /// <summary>
    /// With the game being edited — an editor's world before Play — the plugin's system leaves what
    /// its component moves alone, and the plugin that runs always puts it on its circle; playing, it
    /// goes round; and a snapshot from before puts it back, the plugin's own component included.
    /// </summary>
    [Fact]
    public void ThePluginWaitsWhileTheGameIsEditedAndASnapshotPutsItsWorkBack()
    {
        using var world = World.Create();
        Assert.Equal(GameMode.Playing, world.GameMode);

        ulong entity = Spawned(world);
        ComponentLayout orbit = world.LayoutOf("Orbit");
        Assert.True(world.AddComponent(entity, orbit.Id));
        world.WriteComponent(entity, orbit.Id, orbit["radius"].Offset, BitConverter.GetBytes(2f));

        world.GameMode = GameMode.Editing;
        for (int frame = 0; frame < 10; frame++)
        {
            Assert.True(world.RunBevyFrame());
        }

        Assert.Equal(0f, Read(world, entity, orbit, "angle"));
        Assert.Equal(2f, TransformOf(world, entity).TranslationX);

        using WorldSnapshot before = world.Snapshot();
        Assert.Empty(before.Unkept);

        world.GameMode = GameMode.Playing;
        for (int frame = 0; frame < 60; frame++)
        {
            Assert.True(world.RunBevyFrame());
        }

        // A radian a second, for a second.
        Assert.Equal(1f, Read(world, entity, orbit, "angle"), 0.001f);
        Assert.Equal(2f * MathF.Sin(1f), TransformOf(world, entity).TranslationZ, 0.001f);

        SnapshotRestore restored = before.Restore();

        Assert.Empty(restored.Respawned);
        Assert.Equal(0, restored.Despawned);
        Assert.Equal(0f, Read(world, entity, orbit, "angle"));
        Assert.Equal(2f, Read(world, entity, orbit, "radius"));
        Assert.Equal(0f, TransformOf(world, entity).TranslationZ);
    }

    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static Transform TransformOf(World world, ulong entity)
    {
        var bytes = new byte[Unsafe.SizeOf<Transform>()];
        world.ReadComponent(entity, world.Transform().Id, bytes);
        return MemoryMarshal.Read<Transform>(bytes);
    }

    private static float Read(World world, ulong entity, ComponentLayout layout, string field)
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return BitConverter.ToSingle(bytes, layout[field].Offset);
    }
}
