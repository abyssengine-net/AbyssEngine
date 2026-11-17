using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Characters3DEditing>]

namespace Abyss.Physics3D;

/// <summary>
/// A Character Controller 3D added in the editor brings what it moves as: a Rigidbody 3D, Kinematic,
/// and a Capsule Collider 3D fitted to what the entity draws, in the same step of the undo; and the
/// Inspector says under one with no capsule that it does not move as a character, and under one whose
/// capsule lies along X or Z that it stands up.
/// </summary>
[EditorOnly]
public sealed class Characters3DEditing : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CharacterController3D _) =>
        {
            ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
            ComponentId capsule = world.Component<CapsuleCollider3D>().Id;
            if (world.AddComponent(entity, rigidbody))
            {
                Rigidbody3D body = Read<Rigidbody3D>(world, entity, rigidbody);
                body.Type = BodyType3D.Kinematic;
                Write(world, entity, rigidbody, body);
            }

            if (world.AddComponent(entity, capsule))
            {
                world.FillAddedInEditor(entity, capsule);
            }
        });

        schedule.NoteInEditor(static (World world, ulong entity, in CharacterController3D _) =>
        {
            ComponentId capsule = world.Component<CapsuleCollider3D>().Id;
            ComponentId box = world.Component<BoxCollider3D>().Id;
            ComponentId[] carried = world.ComponentsOf(entity);
            if (!carried.Contains(capsule))
            {
                return carried.Contains(box)
                    ? null
                    : "Its entity has no Capsule or Box Collider 3D, so it does not move as a character: a Character Controller 3D moves as its entity's capsule or box.";
            }

            return Read<CapsuleCollider3D>(world, entity, capsule).Direction != CapsuleDirection3D.Y
                ? "Its capsule stands up as it moves, whatever its Direction says."
                : null;
        });
    }

    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    private static void Write<T>(World world, ulong entity, ComponentId component, T value)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        MemoryMarshal.Write(bytes, in value);
        world.WriteComponent(entity, component, 0, bytes);
    }
}
