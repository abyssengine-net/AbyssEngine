using System.Numerics;
using System.Runtime.InteropServices;

namespace Abyss.Core.Tests;

/// <summary>A component of a flag, which marshaling sizes at four bytes and the world at one.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Opened
{
    public bool Open;
}

/// <summary>
/// The editor's hooks on a component of a flag (<see cref="Opened"/>), which marshaling sizes at four
/// bytes and the world at one: each reads and writes the component as the world holds it.
/// </summary>
public sealed class EditorHooksOfAFlagTests
{
    /// <summary>Filled as it is added, said in the Inspector, following its sprite and edited in the Scene view.</summary>
    [Fact]
    public void EachHookTakesAComponentOfAFlag()
    {
        using World world = World.Create();
        ComponentType<Opened> opened = Opened.Register(world);
        using var schedule = new Schedule(world);
        schedule.WhenAddedInEditor((World _, ulong _, ref Opened open) => open.Open = true);
        schedule.NoteInEditor((World _, ulong _, in Opened open) => open.Open ? "open" : "shut");
        schedule.WhenSpriteResizedInEditor((World _, ulong _, Vector2 _, Vector2 _, ref Opened open) => open.Open = false);
        schedule.EditInScene(
            "Edit Opened",
            static (World _, ulong _, in Opened _, SceneEditHandles handles) => handles.Dot(Vector2.Zero),
            static (World _, ulong _, ref Opened open, in SceneEdit _) => open.Open = true);

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(opened.Id), 1);
        world.Apply(commands);
        ulong entity = batch.Entities[0];

        world.FillAddedInEditor(entity, opened.Id);
        Assert.Equal("open", world.NoteInEditor(entity, opened.Id));
        world.FollowSpriteResize(entity, Vector2.One, 2f * Vector2.One);
        Assert.Equal("shut", world.NoteInEditor(entity, opened.Id));

        byte[] bytes = Assert.IsType<byte[]>(world.SceneEditBytes(entity, opened.Id));
        Assert.Equal([(byte)0], bytes);
        Assert.True(world.SceneHandles(entity, opened.Id, bytes, new SceneEditHandles()));
        Assert.Equal([(byte)1], Assert.IsType<byte[]>(world.SceneEdited(entity, opened.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, Vector2.Zero, false, false))));
    }
}
