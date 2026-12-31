using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One move a provider of colliders is asked about, in the world: a ball swept from one place to another; see <see cref="WorldColliders.Register"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ColliderCast
{
    /// <summary>Where the ball's middle starts.</summary>
    public Vector3 From;

    /// <summary>Where it would end.</summary>
    public Vector3 To;

    /// <summary>How far from its middle it meets a collider: for a particle, half its size times Radius Scale; 0 for a ray.</summary>
    public float Radius;
}

/// <summary>What a provider of colliders says a move met first; see <see cref="WorldColliders.Register"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ColliderHit
{
    /// <summary>How far along the move it met it, from 0, where it started, to 1, where it would end.</summary>
    public float Fraction;

    /// <summary>Where the ball's middle was as it met it, in the world, left just clear of the surface.</summary>
    public Vector3 Point;

    /// <summary>The way the surface faces there, of length one.</summary>
    public Vector3 Normal;

    /// <summary>Whether it met something.</summary>
    /// <remarks>One byte, as C's <c>bool</c> is in a provider's own mirror of this struct, then three of padding.</remarks>
    public bool Met;

    /// <summary>The entity it met; 0 for none known.</summary>
    public ulong Entity;
}

/// <summary>A physics package registered as a provider of colliders: its id, its package's, the name it is shown by, and whether it is 2D.</summary>
/// <param name="Id">Its stable id: its package's.</param>
/// <param name="Name">What it is shown as.</param>
/// <param name="Flat">Whether it is 2D, met by particle emitters drawn flat on Auto.</param>
public readonly record struct ColliderProvider(string Id, string Name, bool Flat);

/// <summary>
/// The physics packages' colliders, as the engine casts balls against them: what a particle emitter's
/// Collision module meets in World mode, and what a Third Person shot keeps out of.
/// </summary>
/// <remarks>
/// A physics package registers itself as a provider, with a native function the engine calls with a
/// batch of moves; the engine itself knows no package. A ball that begins inside a collider and goes
/// on out of it meets nothing as it leaves, so a camera cast from inside its player is not stopped by
/// the player.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldColliders(World world)
{
    /// <summary>
    /// The version of the colliders' contract this binding was written against:
    /// <see cref="ColliderCast"/>, <see cref="ColliderHit"/> and the function
    /// <see cref="Register"/> takes. A provider registers with it.
    /// </summary>
    public const uint Version = 1;

    /// <summary>
    /// Registers a physics package's colliders, in place of a provider with the same id: particle
    /// emitters in World mode naming <paramref name="id"/>, or on Auto suiting it (2D for one drawn flat,
    /// 3D for one that is not), and cameras, which use the first 3D one, cast against them.
    /// <paramref name="cast"/> is called on the engine's thread with <paramref name="context"/>, the moves
    /// and as many hits to write, and the layers they meet, one bit a layer; it returns 0, or a negative
    /// number where it could not cast. Native to native, or an <c>UnmanagedCallersOnly</c> method's
    /// address.
    /// </summary>
    /// <param name="id">Its stable id: its package's, <c>abyss.physics2d</c>.</param>
    /// <param name="name">What it is shown as: <c>Physics 2D</c>.</param>
    /// <param name="flat">Whether it is 2D, reading X and Y alone.</param>
    /// <param name="cast">Its function: <c>int (nint context, ColliderCast* casts, uint count, uint layers, ColliderHit* hits)</c>, called with the C convention.</param>
    /// <param name="context">What its function is handed back each call.</param>
    /// <exception cref="AbyssException">Another version of the contract, or no id.</exception>
    public void Register(string id, string name, bool flat, delegate* unmanaged[Cdecl]<nint, ColliderCast*, uint, uint, ColliderHit*, int> cast, nint context)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        byte[] idBytes = Encoding.UTF8.GetBytes(id);
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        lock (world.CollidersLock)
        {
            fixed (byte* idFirst = idBytes)
            fixed (byte* nameFirst = nameBytes)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_colliders_register(world.CheckedHandle, idFirst, (uint)idBytes.Length, nameFirst, (uint)nameBytes.Length, flat ? 1u : 0u, Version, (nint)cast, context));
            }
        }
    }

    /// <summary>Unregisters the provider of colliders <paramref name="id"/>, whose function is called no more: whether there was one.</summary>
    /// <remarks>
    /// None once the frame loop has ended, which took the world and every provider with it: a
    /// package's plugin stopped as the editor closes lets go of its own after that, and is told there
    /// was nothing to unregister rather than that the world is gone; see <see cref="World.LoopEnded"/>.
    /// </remarks>
    public bool Unregister(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (world.LoopEnded)
        {
            return false;
        }

        byte[] idBytes = Encoding.UTF8.GetBytes(id);
        uint found;
        lock (world.CollidersLock)
        {
            fixed (byte* first = idBytes)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_colliders_unregister(world.CheckedHandle, first, (uint)idBytes.Length, &found));
            }
        }

        return found != 0;
    }

    /// <summary>The providers of colliders registered, in the order they were.</summary>
    public IReadOnlyList<ColliderProvider> Providers
    {
        get
        {
            string text;
            lock (world.CollidersLock)
            {
                nint handle = world.CheckedHandle;
                text = World.CallForText(
                    (output, capacity, written) => AbyssFfi.abyss_colliders(handle, output, capacity, written),
                    nameof(AbyssFfi.abyss_colliders));
            }

            using var document = JsonDocument.Parse(text);
            return
            [
                .. document.RootElement.EnumerateArray().Select(provider => new ColliderProvider(
                    provider.GetProperty("id").GetString() ?? string.Empty,
                    provider.GetProperty("name").GetString() ?? string.Empty,
                    provider.GetProperty("flat").GetBoolean())),
            ];
        }
    }
}

public sealed partial class World
{
    /// <summary>What calls about colliders take turns on, as a game's systems running together ask.</summary>
    internal readonly object CollidersLock = new();

    /// <summary>The physics packages' colliders, as particles and cameras cast against them; see <see cref="WorldColliders"/>.</summary>
    public WorldColliders Colliders => new(this);
}
