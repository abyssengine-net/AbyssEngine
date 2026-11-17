using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Characters2DEditing>]

namespace Abyss.Physics2D;

/// <summary>
/// A Character Controller 2D put on an entity in the editor brings what it moves with: a Rigidbody 2D,
/// Kinematic and never turned, and a Capsule Collider 2D fitted to what the entity draws, each where
/// the entity has none, all in the one step of the undo that put the controller on.
/// </summary>
[EditorOnly]
public sealed class Characters2DEditing : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CharacterController2D _) =>
        {
            ComponentId rigidbody = world.Component<Rigidbody2D>().Id;
            ComponentId capsule = world.Component<CapsuleCollider2D>().Id;
            if (world.AddComponent(entity, rigidbody))
            {
                Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody2D>()];
                world.ReadComponent(entity, rigidbody, bytes);
                Rigidbody2D body = MemoryMarshal.Read<Rigidbody2D>(bytes);
                body.Type = BodyType2D.Kinematic;
                body.FreezeRotation = true;
                MemoryMarshal.Write(bytes, in body);
                world.WriteComponent(entity, rigidbody, 0, bytes);
            }

            if (world.AddComponent(entity, capsule))
            {
                world.FillAddedInEditor(entity, capsule);
            }
        });
    }
}
