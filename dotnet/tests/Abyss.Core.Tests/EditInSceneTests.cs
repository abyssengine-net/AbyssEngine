using System.Numerics;
using System.Runtime.InteropServices;

namespace Abyss.Core.Tests;

/// <summary>A plank: how long it is, and where its middle is.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Plank
{
    public Vector2 Size;
    public Vector2 Offset;
}

/// <summary>
/// A component a plugin edits in the editor's Scene view: listed with its button, its handles said of
/// its bytes, and an edit made of a copy, nothing written; a plugin that throws said in the logs; and
/// let go of with its schedule.
/// </summary>
public sealed class EditInSceneTests
{
    [Fact]
    public void AComponentAPluginEditsInTheSceneIsSaidAndEditedAsItAsks()
    {
        using World world = World.Create();
        ComponentType<Plank> plank = world.RegisterComponent<Plank>([new ComponentFieldSpec("Size", 0, FieldKind.F32, 2), new ComponentFieldSpec("Offset", 8, FieldKind.F32, 2)], "Plank");
        ComponentType<Transform> transform = world.Transform();
        ulong bare = Spawned(world, transform.Id);
        ulong held = Spawned(world, transform.Id, plank.Id);
        world.WriteComponent(held, plank.Id, 0, MemoryMarshal.AsBytes<Plank>([new Plank { Size = new Vector2(2f, 1f), Offset = new Vector2(0.5f, 0f) }]));

        var plugins = new Schedule(world);
        Assert.Empty(Plugins(world));
        plugins.EditInScene(
            "Edit Plank",
            static (World _, ulong _, in Plank plank, SceneEditHandles handles) =>
            {
                handles.Color = new Color(0f, 1f, 0f, 0f);
                handles.Deletable = true;
                handles.Dot(plank.Offset + new Vector2(plank.Size.X / 2f, 0f));
                handles.Dot(plank.Offset - new Vector2(plank.Size.X / 2f, 0f));
                handles.Line(plank.Offset - new Vector2(plank.Size.X / 2f, 0f), plank.Offset + new Vector2(plank.Size.X / 2f, 0f));
            },
            static (World _, ulong _, ref Plank plank, in SceneEdit edit) =>
            {
                if (edit.Kind == SceneEditKind.Moved && edit.Index == 0)
                {
                    float left = plank.Offset.X - (plank.Size.X / 2f);
                    plank.Size.X = edit.At.X - left;
                    plank.Offset.X = (edit.At.X + left) / 2f;
                }
            });

        Assert.Equal([new SceneEditable(plank.Id, "Edit Plank")], Plugins(world));
        Assert.Null(world.SceneEditBytes(bare, plank.Id));
        Assert.Null(world.SceneEditBytes(held, transform.Id));
        byte[] bytes = Assert.IsType<byte[]>(world.SceneEditBytes(held, plank.Id));

        var handles = new SceneEditHandles();
        Assert.True(world.SceneHandles(held, plank.Id, bytes, handles));
        Assert.Equal([new Vector2(1.5f, 0f), new Vector2(-0.5f, 0f)], handles.Dots);
        Assert.Equal([(new Vector2(-0.5f, 0f), new Vector2(1.5f, 0f))], handles.Lines);
        Assert.True(handles.Deletable);
        Assert.Equal(new Color(0f, 1f, 0f, 0f), handles.Color);

        // Its right end dragged out to 3: the left staying, made of a copy and nothing written.
        byte[] after = Assert.IsType<byte[]>(world.SceneEdited(held, plank.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, new Vector2(3f, 0f), false, false)));
        Plank stretched = MemoryMarshal.Read<Plank>(after);
        Assert.Equal((new Vector2(3.5f, 1f), new Vector2(1.25f, 0f)), (stretched.Size, stretched.Offset));
        Assert.Equal(bytes, world.SceneEditBytes(held, plank.Id));

        // Said again, the handles start empty; what no plugin edits says nothing; bytes of another size are refused.
        Assert.True(world.SceneHandles(held, plank.Id, after, handles));
        Assert.Equal(2, handles.Dots.Count);
        Assert.False(world.SceneHandles(held, transform.Id, bytes, handles));
        Assert.Empty(handles.Dots);
        Assert.False(handles.Deletable);
        Assert.Null(world.SceneEdited(held, plank.Id, [1, 2, 3], new SceneEdit(SceneEditKind.Moved, 0, Vector2.Zero, false, false)));

        // One that throws is said in the logs, and nothing comes of it.
        var plugins2 = new Schedule(world);
        plugins2.EditInScene(
            "Edit Plank",
            static (World _, ulong _, in Plank _, SceneEditHandles _) => throw new InvalidOperationException("no handles"),
            static (World _, ulong _, ref Plank _, in SceneEdit _) => throw new InvalidOperationException("no edit"));
        LogReader reader = LogReader.FromNow();
        Assert.False(world.SceneHandles(held, plank.Id, bytes, handles));
        Assert.Null(world.SceneEdited(held, plank.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, Vector2.Zero, false, false)));
        var said = new List<LogEntry>();
        reader.Read(said);
        Assert.Contains(said, entry => entry.Message.Contains("no handles", StringComparison.Ordinal));
        Assert.Contains(said, entry => entry.Message.Contains("no edit", StringComparison.Ordinal));

        // Let go of with the schedule that asked.
        plugins2.Dispose();
        Assert.Empty(Plugins(world));
        Assert.Null(world.SceneEditBytes(held, plank.Id));
        plugins.Dispose();
    }

    private static ulong Spawned(World world, params ComponentId[] components)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(components), 1).Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>What a plugin asked the editor to edit in its Scene view: not the engine's own, a Line's points, edited as a choice.</summary>
    private static IReadOnlyList<SceneEditable> Plugins(World world) => [.. world.EditableInScene.Where(each => each.Choice is null)];
}
