using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One particle's move this frame, in the world, as a provider of particle colliders is asked about it; see <see cref="WorldParticles.RegisterColliders"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ParticleCast
{
    /// <summary>Where it was.</summary>
    public Vector3 From;

    /// <summary>Where it went.</summary>
    public Vector3 To;

    /// <summary>How far from its middle it meets a collider: half its size, times Radius Scale.</summary>
    public float Radius;
}

/// <summary>What a provider of particle colliders says a particle met first along its move; see <see cref="WorldParticles.RegisterColliders"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ParticleHit
{
    /// <summary>How far along the move it met it, from 0, where it was, to 1, where it went.</summary>
    public float Fraction;

    /// <summary>Where its middle was as it met it, in the world.</summary>
    public Vector3 Point;

    /// <summary>The way the surface faces there, of length one.</summary>
    public Vector3 Normal;

    /// <summary>1 where it met something, 0 where it met nothing, and the rest says nothing.</summary>
    public uint Met;

    /// <summary>The entity it met; 0 for none known.</summary>
    public ulong Entity;
}

/// <summary>One particle as code reads it, in the world; see <see cref="WorldParticles.Read(ulong, Span{Particle})"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Particle
{
    /// <summary>Where it is.</summary>
    public Vector3 Position;

    /// <summary>How fast it goes, and which way, in units a second: all that carries it.</summary>
    public Vector3 Velocity;

    /// <summary>How long it has lived, in seconds.</summary>
    public float Age;

    /// <summary>How long it lives, in seconds.</summary>
    public float Lifetime;

    /// <summary>How big it is along X, Y and Z.</summary>
    public Vector3 Size;

    /// <summary>Its color, linear, red, green, blue and alpha.</summary>
    public Vector4 Color;
}

/// <summary>A physics package registered as a provider of particle colliders: its id, its package's, the name it is shown by, and whether it is 2D.</summary>
/// <param name="Id">Its stable id: its package's.</param>
/// <param name="Name">What it is shown as.</param>
/// <param name="Flat">Whether it is 2D, met by emitters drawn flat on Auto.</param>
public readonly record struct ParticleColliderProvider(string Id, string Name, bool Flat);

/// <summary>What a parent's particle does that fires a sub-emitter.</summary>
public enum SubEmitterTrigger
{
    /// <summary>As it is sent out: a cycle that goes where it goes for as long as it lives.</summary>
    Birth,

    /// <summary>As it meets something: one cycle where it met it.</summary>
    Collision,

    /// <summary>As its life ends: one cycle where it ended.</summary>
    Death,
}

/// <summary>A sub-emitter of an emitter's: the entity it is on, and what fires it; see <see cref="WorldParticles.SubEmitters"/>.</summary>
/// <param name="Entity">The entity its Particle Emitter is on.</param>
/// <param name="Trigger">What its parent's particles do that fires it.</param>
public readonly record struct ParticleSubEmitter(ulong Entity, SubEmitterTrigger Trigger);

/// <summary>How a Particle Emitter was as of the last frame.</summary>
/// <param name="Count">How many particles it had out.</param>
/// <param name="Playing">Whether it was in a cycle, sending particles out.</param>
public readonly record struct ParticleState(int Count, bool Playing);

/// <summary>How what the editor plays while the game is edited was as of the last frame; see <see cref="WorldParticles.Preview"/>.</summary>
/// <param name="Seconds">How long it has played since it started, held while paused.</param>
/// <param name="Emitters">How many emitters play: none where nothing picked has one, on it or under it.</param>
/// <param name="Count">How many particles they have out, together.</param>
/// <param name="Playing">Whether any of them is in a cycle, sending particles out.</param>
public readonly record struct ParticlePreviewState(float Seconds, int Emitters, int Count, bool Playing);

/// <summary>
/// Particles, as a game plays them from its code: an entity's <c>ParticleEmitter</c> played, stopped
/// and asked to emit, and asked how it is.
/// </summary>
/// <remarks>
/// <para>
/// <b>An emitter plays as it says</b>: as play starts if it plays on awake, or as it is spawned
/// while the game plays, sending particles out cycle after cycle while it loops. What is asked here
/// is done on the next frame the game plays, in the order it was asked.
/// </para>
/// <para>
/// In the editor, a game's particles move only while it plays, hold still while it is paused, and
/// are all gone as it stops. While it is edited, the editor plays what is picked instead
/// (<see cref="Preview"/>).
/// </para>
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldParticles(World world)
{
    private const uint Playing = 0;
    private const uint Stopping = 1;
    private const uint Emitting = 2;

    /// <summary>Starts the emitter on an entity on a cycle, unless it is in one.</summary>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no particles.</exception>
    public void Play(ulong entity) => Ask(entity, Playing, 0);

    /// <summary>
    /// Stops the emitter on an entity sending particles out; those out live out their lives, or, with
    /// <paramref name="clear"/>, go at once.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no particles.</exception>
    public void Stop(ulong entity, bool clear = false) => Ask(entity, Stopping, clear ? 1u : 0u);

    /// <summary>
    /// Sends <paramref name="count"/> particles out of the emitter on an entity at once, playing or
    /// not, as far as its most allows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is below zero.</exception>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no particles.</exception>
    public void Emit(ulong entity, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Ask(entity, Emitting, (uint)count);
    }

    /// <summary>How the emitter on an entity was as of the last frame: none out and not playing for one that has not moved yet.</summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public ParticleState StateOf(ulong entity)
    {
        uint count;
        uint playing;
        lock (world.ParticlesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_particles_state(world.Handle, entity, &count, &playing),
                nameof(AbyssFfi.abyss_particles_state));
        }

        return new ParticleState((int)count, playing != 0);
    }

    /// <summary>
    /// Has the editor play the emitters on and under <paramref name="picked"/> while the game is
    /// edited, each from its start whatever its Play On Awake says, held where they are while
    /// <paramref name="paused"/>: from their start as what is picked changes, and none for none.
    /// What a game's code asks is not done meanwhile.
    /// </summary>
    /// <exception cref="AbyssException">An id packs no entity.</exception>
    public void Preview(IReadOnlyList<ulong> picked, bool paused)
    {
        ArgumentNullException.ThrowIfNull(picked);
        ulong[] ids = [.. picked];
        lock (world.ParticlesLock)
        {
            fixed (ulong* first = ids)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_particles_preview(world.Handle, first, (uint)ids.Length, paused ? 1u : 0u),
                    nameof(AbyssFfi.abyss_particles_preview));
            }
        }
    }

    /// <summary>Starts what the editor plays again from nothing on the next frame; see <see cref="Preview"/>.</summary>
    public void RestartPreview()
    {
        lock (world.ParticlesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_particles_preview_restart(world.Handle),
                nameof(AbyssFfi.abyss_particles_preview_restart));
        }
    }

    /// <summary>How what the editor plays was as of the last frame; see <see cref="Preview"/>.</summary>
    public ParticlePreviewState PreviewState
    {
        get
        {
            float seconds;
            uint emitters;
            uint count;
            uint playing;
            lock (world.ParticlesLock)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_particles_preview_state(world.Handle, &seconds, &emitters, &count, &playing),
                    nameof(AbyssFfi.abyss_particles_preview_state));
            }

            return new ParticlePreviewState(seconds, (int)emitters, (int)count, playing != 0);
        }
    }

    /// <summary>
    /// The version of the particle colliders' contract this binding was written against:
    /// <see cref="ParticleCast"/>, <see cref="ParticleHit"/> and the function
    /// <see cref="RegisterColliders"/> takes. A provider registers with it.
    /// </summary>
    public const uint CollidersVersion = 1;

    /// <summary>
    /// Registers a physics package's colliders for particles to meet, in place of a provider with the
    /// same id: an emitter whose Collision module is in World mode, naming <paramref name="id"/> or on
    /// Auto suiting it (2D for one drawn flat, 3D for one that is not), has its particles' moves cast
    /// against them once a frame. <paramref name="cast"/> is called on the engine's thread with
    /// <paramref name="context"/>, the moves and as many hits to write, and the layers they meet, one
    /// bit a layer; it returns 0, or a negative number where it could not cast. Native to native, or
    /// an <c>UnmanagedCallersOnly</c> method's address.
    /// </summary>
    /// <param name="id">Its stable id: its package's, <c>abyss.physics2d</c>.</param>
    /// <param name="name">What it is shown as: <c>Physics 2D</c>.</param>
    /// <param name="flat">Whether it is 2D, reading X and Y alone.</param>
    /// <param name="cast">Its function: <c>int (nint context, ParticleCast* casts, uint count, uint layers, ParticleHit* hits)</c>, called with the C convention.</param>
    /// <param name="context">What its function is handed back each call.</param>
    /// <exception cref="AbyssException">Another version of the contract, or no id. Nothing in a world with no particles, which nothing meets in.</exception>
    public void RegisterColliders(string id, string name, bool flat, delegate* unmanaged[Cdecl]<nint, ParticleCast*, uint, uint, ParticleHit*, int> cast, nint context)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        byte[] idBytes = Encoding.UTF8.GetBytes(id);
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        lock (world.ParticlesLock)
        {
            fixed (byte* idFirst = idBytes)
            fixed (byte* nameFirst = nameBytes)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_particle_colliders_register(world.Handle, idFirst, (uint)idBytes.Length, nameFirst, (uint)nameBytes.Length, flat ? 1u : 0u, CollidersVersion, (nint)cast, context),
                    nameof(AbyssFfi.abyss_particle_colliders_register));
            }
        }
    }

    /// <summary>Unregisters the provider of particle colliders <paramref name="id"/>, whose function is called no more: whether there was one.</summary>
    /// <remarks>
    /// None once the frame loop has ended, which took the world and every provider with it: a
    /// package's plugin stopped as the editor closes lets go of its own after that, and is told there
    /// was nothing to unregister rather than that the world is gone; see <see cref="World.LoopEnded"/>.
    /// </remarks>
    public bool UnregisterColliders(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (world.LoopEnded)
        {
            return false;
        }

        byte[] idBytes = Encoding.UTF8.GetBytes(id);
        uint found;
        lock (world.ParticlesLock)
        {
            fixed (byte* first = idBytes)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_particle_colliders_unregister(world.Handle, first, (uint)idBytes.Length, &found),
                    nameof(AbyssFfi.abyss_particle_colliders_unregister));
            }
        }

        return found != 0;
    }

    /// <summary>The providers of particle colliders registered, in the order they were.</summary>
    public IReadOnlyList<ParticleColliderProvider> Colliders
    {
        get
        {
            string text;
            lock (world.ParticlesLock)
            {
                nint handle = world.Handle;
                text = World.CallForText(
                    (output, capacity, written) => AbyssFfi.abyss_particle_colliders(handle, output, capacity, written),
                    nameof(AbyssFfi.abyss_particle_colliders));
            }

            using var document = JsonDocument.Parse(text);
            return
            [
                .. document.RootElement.EnumerateArray().Select(provider => new ParticleColliderProvider(
                    provider.GetProperty("id").GetString() ?? string.Empty,
                    provider.GetProperty("name").GetString() ?? string.Empty,
                    provider.GetProperty("flat").GetBoolean())),
            ];
        }
    }

    /// <summary>
    /// The sub-emitters of the emitter on <paramref name="entity"/>, in the order they are under it:
    /// each emitter under it with a Sub Emitter module whose nearest emitter above is it, as the
    /// engine fires them. None where it carries no emitter.
    /// </summary>
    public IReadOnlyList<ParticleSubEmitter> SubEmitters(ulong entity)
    {
        string text;
        lock (world.ParticlesLock)
        {
            nint handle = world.Handle;
            text = World.CallForText(
                (output, capacity, written) => AbyssFfi.abyss_particle_sub_emitters(handle, entity, output, capacity, written),
                nameof(AbyssFfi.abyss_particle_sub_emitters));
        }

        using var document = JsonDocument.Parse(text);
        return
        [
            .. document.RootElement.EnumerateArray().Select(sub => new ParticleSubEmitter(
                sub.GetProperty("entity").GetUInt64(),
                Enum.TryParse(sub.GetProperty("trigger").GetString(), out SubEmitterTrigger trigger) ? trigger : SubEmitterTrigger.Birth)),
        ];
    }

    /// <summary>
    /// Reads the particles of the emitter on an entity as of the last frame into
    /// <paramref name="into"/>, in the world, as many as it holds: how many there are, which may be
    /// more. None for an emitter with none out.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public int Read(ulong entity, Span<Particle> into)
    {
        uint count;
        lock (world.ParticlesLock)
        {
            fixed (Particle* first = into)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_particles_read(world.Handle, entity, first, (uint)into.Length, &count),
                    nameof(AbyssFfi.abyss_particles_read));
            }
        }

        return (int)count;
    }

    /// <summary>The particles of the emitter on an entity as of the last frame, in the world; none for an emitter with none out.</summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public Particle[] Read(ulong entity)
    {
        int count = Read(entity, []);
        var particles = new Particle[count];
        int read = Read(entity, particles);
        return read == count ? particles : particles[..Math.Min(read, count)];
    }

    private void Ask(ulong entity, uint what, uint count)
    {
        lock (world.ParticlesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_particles_ask(world.Handle, entity, what, count),
                nameof(AbyssFfi.abyss_particles_ask));
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>What calls about particles take turns on, as a game's systems running together ask.</summary>
    internal readonly object ParticlesLock = new();

    /// <summary>Particles, as a game plays them from its code; see <see cref="WorldParticles"/>.</summary>
    public WorldParticles Particles => new(this);
}
