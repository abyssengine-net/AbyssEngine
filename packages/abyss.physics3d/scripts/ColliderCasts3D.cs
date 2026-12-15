using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D's colliders, as particles and cameras meet them: the provider of the engine's colliders
/// (<see cref="WorldColliders.Register"/>) a world has, registered once as
/// <c>abyss.physics3d</c>. What it is handed back is a cell of native memory holding the Jolt world it
/// casts in - the game's while it plays, or while it is edited the editor's, kept in step with the
/// entities and never stepped (<see cref="ColliderCasts3DEditing"/>) - written as the world in charge
/// changes. The cell holds Jolt's world itself, not a handle Jolt checks, so a world is left before it
/// is let go of, by <see cref="PhysicsWorld3D.Dispose"/> itself. Kept for the world's life, or until
/// the editor builds its plugins again (<see cref="Drop"/>).
/// </summary>
internal sealed unsafe class ColliderCasts3D : IDisposable
{
    /// <summary>What the provider is registered as: the package's id.</summary>
    internal const string Id = "abyss.physics3d";

    private readonly World _world;
    private nint* _cell;

    private ColliderCasts3D(World world)
    {
        _world = world;
        _cell = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        world.Colliders.Register(
            Id,
            "Physics 3D",
            flat: false,
            (delegate* unmanaged[Cdecl]<nint, ColliderCast*, uint, uint, ColliderHit*, int>)Jolt.ColliderCastAddress(),
            (nint)_cell);
    }

    /// <summary>The world's, registered as its first is asked for.</summary>
    internal static ColliderCasts3D Of(World world)
    {
        if (world.Services.TryGet(out ColliderCasts3D? known))
        {
            return known;
        }

        var made = new ColliderCasts3D(world);
        world.Services.Add(made);
        return made;
    }

    /// <summary>The world's taken away and let go of, where it has one: what the editor's plugins do as they are built again.</summary>
    internal static void Drop(World world)
    {
        if (world.Services.TryGet(out ColliderCasts3D? known))
        {
            world.Services.Remove<ColliderCasts3D>();
            known.Dispose();
        }
    }

    /// <summary>Has particles and cameras meet the colliders of the Jolt world <paramref name="jolt"/>.</summary>
    internal void Use(nint jolt)
    {
        if (_cell != null)
        {
            *_cell = jolt;
        }
    }

    /// <summary>Has particles and cameras meet nothing, where it is <paramref name="jolt"/> they meet: it is going.</summary>
    internal void Leave(nint jolt)
    {
        if (_cell != null && *_cell == jolt)
        {
            *_cell = 0;
        }
    }

    /// <summary>Unregistered, so particles and cameras meet these colliders no more, and the cell let go of.</summary>
    public void Dispose()
    {
        if (_cell == null)
        {
            return;
        }

        _world.Colliders.Unregister(Id);
        NativeMemory.Free(_cell);
        _cell = null;
    }
}
