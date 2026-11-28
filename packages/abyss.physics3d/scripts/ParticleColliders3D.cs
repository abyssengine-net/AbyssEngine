using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D's colliders, as particles meet them: the provider of the engine's particle colliders
/// (<see cref="WorldParticles.RegisterColliders"/>) a world has, registered once as
/// <c>abyss.physics3d</c>. What it is handed back is a cell of native memory holding the Jolt world it
/// casts in - the game's while it plays, or while it is edited the editor's, kept in step with the
/// entities and never stepped (<see cref="Particles3DEditing"/>) - written as the world in charge
/// changes. The cell holds Jolt's world itself, not a handle Jolt checks, so a world is left before it
/// is let go of, by <see cref="PhysicsWorld3D.Dispose"/> itself. Kept for the world's life, or until
/// the editor builds its plugins again (<see cref="Drop"/>).
/// </summary>
internal sealed unsafe class ParticleColliders3D : IDisposable
{
    /// <summary>What the provider is registered as: the package's id.</summary>
    internal const string Id = "abyss.physics3d";

    private readonly World _world;
    private nint* _cell;

    private ParticleColliders3D(World world)
    {
        _world = world;
        _cell = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        world.Particles.RegisterColliders(
            Id,
            "Physics 3D",
            flat: false,
            (delegate* unmanaged[Cdecl]<nint, ParticleCast*, uint, uint, ParticleHit*, int>)Jolt.ParticleCastAddress(),
            (nint)_cell);
    }

    /// <summary>The world's, registered as its first is asked for.</summary>
    internal static ParticleColliders3D Of(World world)
    {
        if (world.Services.TryGet(out ParticleColliders3D? known) && known is not null)
        {
            return known;
        }

        var made = new ParticleColliders3D(world);
        world.Services.Add(made);
        return made;
    }

    /// <summary>The world's taken away and let go of, where it has one: what the editor's plugins do as they are built again.</summary>
    internal static void Drop(World world)
    {
        if (world.Services.TryGet(out ParticleColliders3D? known) && known is not null)
        {
            world.Services.Remove<ParticleColliders3D>();
            known.Dispose();
        }
    }

    /// <summary>Has particles meet the colliders of the Jolt world <paramref name="jolt"/>.</summary>
    internal void Use(nint jolt)
    {
        if (_cell != null)
        {
            *_cell = jolt;
        }
    }

    /// <summary>Has particles meet nothing, where it is <paramref name="jolt"/> they meet: it is going.</summary>
    internal void Leave(nint jolt)
    {
        if (_cell != null && *_cell == jolt)
        {
            *_cell = 0;
        }
    }

    /// <summary>Unregistered, so particles meet these colliders no more, and the cell let go of.</summary>
    public void Dispose()
    {
        if (_cell == null)
        {
            return;
        }

        _world.Particles.UnregisterColliders(Id);
        NativeMemory.Free(_cell);
        _cell = null;
    }
}
