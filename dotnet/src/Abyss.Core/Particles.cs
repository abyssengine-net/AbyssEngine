using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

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
/// Particles as a game controls them from code: an entity's <c>ParticleEmitter</c> played, stopped, told
/// to emit, and queried.
/// </summary>
/// <remarks>
/// An emitter plays as its settings say: when play starts if it plays on awake, or when spawned during
/// play, emitting cycle after cycle while it loops. Requests here take effect on the next played frame,
/// in order. In the editor a game's particles move only during play, freeze while paused and vanish at
/// Stop; while editing, the editor previews the selection instead (<see cref="Preview"/>).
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
                AbyssFfi.abyss_particles_state(world.CheckedHandle, entity, &count, &playing));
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
                    AbyssFfi.abyss_particles_preview(world.CheckedHandle, first, (uint)ids.Length, paused ? 1u : 0u));
            }
        }
    }

    /// <summary>Starts what the editor plays again from nothing on the next frame; see <see cref="Preview"/>.</summary>
    public void RestartPreview()
    {
        lock (world.ParticlesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_particles_preview_restart(world.CheckedHandle));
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
                    AbyssFfi.abyss_particles_preview_state(world.CheckedHandle, &seconds, &emitters, &count, &playing));
            }

            return new ParticlePreviewState(seconds, (int)emitters, (int)count, playing != 0);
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
            nint handle = world.CheckedHandle;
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
                    AbyssFfi.abyss_particles_read(world.CheckedHandle, entity, first, (uint)into.Length, &count));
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
                AbyssFfi.abyss_particles_ask(world.CheckedHandle, entity, what, count));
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
