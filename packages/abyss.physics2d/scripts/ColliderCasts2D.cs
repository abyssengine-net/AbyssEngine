using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// Physics 2D's colliders, as particles meet them: the provider of the engine's colliders
/// (<see cref="WorldColliders.Register"/>) a world has, registered once as
/// <c>abyss.physics2d</c>. What it is handed back is a cell of native memory holding the Box2D world
/// it casts in - the game's while it plays, or while it is edited the editor's, kept in step with the
/// entities and never stepped (<see cref="Particles2DEditing"/>) - written as the world in charge
/// changes, so the engine is never handed a world that is gone. Kept for the world's life, or until
/// the editor builds its plugins again (<see cref="Drop"/>).
/// </summary>
internal sealed unsafe class ColliderCasts2D : IDisposable
{
    /// <summary>What the provider is registered as: the package's id.</summary>
    internal const string Id = "abyss.physics2d";

    private readonly World _world;
    private Box2D.WorldId* _cell;

    private ColliderCasts2D(World world)
    {
        _world = world;
        _cell = (Box2D.WorldId*)NativeMemory.AllocZeroed((nuint)sizeof(Box2D.WorldId));
        world.Colliders.Register(
            Id,
            "Physics 2D",
            flat: true,
            (delegate* unmanaged[Cdecl]<nint, ColliderCast*, uint, uint, ColliderHit*, int>)Box2D.ColliderCastAddress(),
            (nint)_cell);
    }

    /// <summary>The world's, registered as its first is asked for.</summary>
    internal static ColliderCasts2D Of(World world)
    {
        if (world.Services.TryGet(out ColliderCasts2D? known))
        {
            return known;
        }

        var made = new ColliderCasts2D(world);
        world.Services.Add(made);
        return made;
    }

    /// <summary>The world's taken away and let go of, where it has one: what the editor's plugins do as they are built again.</summary>
    internal static void Drop(World world)
    {
        if (world.Services.TryGet(out ColliderCasts2D? known))
        {
            world.Services.Remove<ColliderCasts2D>();
            known.Dispose();
        }
    }

    /// <summary>Has particles meet the colliders of <paramref name="box2d"/>.</summary>
    internal void Use(Box2D.WorldId box2d)
    {
        if (_cell != null)
        {
            *_cell = box2d;
        }
    }

    /// <summary>Has particles meet nothing, where it is <paramref name="box2d"/> they meet: it is going.</summary>
    internal void Leave(Box2D.WorldId box2d)
    {
        if (_cell != null && *_cell == box2d)
        {
            *_cell = default;
        }
    }

    /// <summary>Unregistered, so particles meet these colliders no more, and the cell let go of.</summary>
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
