using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Orbit;

[assembly: AbyssPlugin<TweenCheck>]

namespace Abyss.Orbit;

/// <summary>Which tween the tweens scene's panel gives an entity.</summary>
public enum TweenShow
{
    /// <summary>Its place, there and back, by <see cref="Tweened.By"/>.</summary>
    Slide,

    /// <summary>Its size, to <see cref="Tweened.By"/> and back, on real time: it keeps its pace when the game is slowed.</summary>
    Pulse,

    /// <summary>Its point light's color, to <see cref="Tweened.By"/> and back, and how bright it is.</summary>
    Glow,

    /// <summary>Its <see cref="Wobble"/>'s height, to <see cref="Tweened.By"/>'s X and back: a game's own field.</summary>
    Bob,

    /// <summary>
    /// The light its material gives, to <see cref="Tweened.By"/> (red, green, blue) and back: a material's value, the
    /// material itself changed, which is this entity's alone in the scene.
    /// </summary>
    Shine,

    /// <summary>
    /// How fast its body turns, from <see cref="Tweened.By"/> backwards to <see cref="Tweened.By"/> and back: a
    /// package's field, Physics 3D's, which turns the body one way, then the other.
    /// </summary>
    Twirl,
}

/// <summary>
/// An entity of <c>scenes/tweens.scene</c> whose tween its panel, <see cref="TweensView"/>, starts, stops and
/// completes.
/// </summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Tweened
{
    /// <summary>Which tween it is.</summary>
    [Tooltip("Which tween the panel gives it.")]
    public TweenShow Show;

    /// <summary>How far it slides, the size it grows to, the color it turns, how high it bobs, or how fast it twirls.</summary>
    [Tooltip("How far it slides, the size it grows to, the color it turns (red, green, blue), how high it bobs (X), or how fast it twirls, in degrees a second.")]
    public Vector3 By;

    /// <summary>How long one way takes, in seconds.</summary>
    [Range(0.1f, 5f)]
    [Tooltip("How long one way takes, in seconds.")]
    public float Seconds = 1.5f;
}

/// <summary>Turned a quarter at a time by a flow, which waits for each turn before the next.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spinner
{
    /// <summary>How long a quarter turn takes, in seconds.</summary>
    [Range(0.1f, 3f)]
    [Tooltip("How long a quarter turn takes, in seconds.")]
    public float Seconds = 0.6f;

    /// <summary>How long it rests between turns, in seconds.</summary>
    [Range(0f, 3f)]
    [Tooltip("How long it rests between turns, in seconds.")]
    public float Rest = 0.4f;
}

/// <summary>Hops up and drops back by a system, which starts each hop through its commands.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Hopper
{
    /// <summary>How high it hops, in meters.</summary>
    [Range(0f, 5f)]
    [Tooltip("How high it hops, in meters.")]
    public float Height = 1.5f;

    /// <summary>How long it stays up, or down, in seconds.</summary>
    [Range(0.2f, 5f)]
    [Tooltip("How long it stays up, or down, in seconds.")]
    public float Every = 1.2f;

    /// <summary>Where it stood as the game began.</summary>
    [HideInInspector]
    public Vector3 Home;

    /// <summary>Whether <see cref="Home"/> is set: 1, or not yet: 0.</summary>
    [HideInInspector]
    public int Placed;

    /// <summary>Whether it is up: 1, or down: 0.</summary>
    [HideInInspector]
    public int Up;

    /// <summary>How long it has been up, or down, in seconds.</summary>
    [HideInInspector]
    public float Since;
}

/// <summary>
/// The tweens of <c>scenes/tweens.scene</c> that are not its panel's: a flow awaiting each turn of a
/// <see cref="Spinner"/>, and a system hopping each <see cref="Hopper"/> through its commands.
/// </summary>
/// <remarks>
/// Added at every Play, whatever the scene: the flow waits for a spinner to turn up, and the system has
/// nothing to do where there is no hopper.
/// </remarks>
public sealed class TweenCheck : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Spinner> spinner = world.Component<Spinner>();
        ComponentType<Hopper> hopper = world.Component<Hopper>();

        schedule.AddFlow("Spinner", async flow =>
        {
            using Query spinners = flow.World.CreateQuery(spinner.Read());
            ulong spun = 0;
            await flow.Until(() => (spun = First(spinners)) != 0);

            flow.World.TryRead(spun, out Spinner spin);
            flow.World.TryRead(spun, out Transform start);
            Quaternion facing = start.Rotation;
            Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            while (true)
            {
                facing = Quaternion.Normalize(quarter * facing);

                // False when the turn did not get there: stopped, or replaced by another.
                await flow.Tween(spun, Fields.Transform.Rotation, to: facing, seconds: spin.Seconds, ease: Ease.OutBack);
                await flow.Seconds(spin.Rest);
            }
        });

        schedule.Add("Hopper", [transform.Read(), hopper.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(0);
                Span<Hopper> hoppers = chunk.GetSpan<Hopper>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int at = 0; at < hoppers.Length; at++)
                {
                    ref Hopper hop = ref hoppers[at];
                    if (hop.Placed == 0)
                    {
                        hop.Home = transforms[at].Translation;
                        hop.Placed = 1;
                    }

                    hop.Since += context.DeltaTime;
                    if (hop.Since < hop.Every)
                    {
                        continue;
                    }

                    hop.Since = 0f;
                    hop.Up = 1 - hop.Up;
                    Vector3 to = hop.Up == 1 ? hop.Home + new Vector3(0f, hop.Height, 0f) : hop.Home;
                    context.Commands.Tween(entities[at], Fields.Transform.Translation, to, seconds: hop.Every * 0.8f, ease: hop.Up == 1 ? Ease.OutQuad : Ease.OutBounce);
                }
            }
        }, structural: StructuralAccess.None.AndAnimate);
    }

    /// <summary>The first entity <paramref name="query"/> finds, or 0 for none.</summary>
    private static ulong First(Query query)
    {
        using ChunkCollection chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            if (chunk.Entities.Length > 0)
            {
                return chunk.Entities[0];
            }
        }

        return 0;
    }
}
