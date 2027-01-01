using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// How a tween eases from where it starts to where it goes: Robert Penner's eases, each <c>In</c> (slow at first),
/// <c>Out</c> (slowing at the end) or <c>InOut</c> (slow at both ends).
/// </summary>
public enum Ease
{
    /// <summary>At an even pace.</summary>
    Linear,

    /// <summary>Slow at first, by the square of the time.</summary>
    InQuad,

    /// <summary>Fast at first, slowing by the square of the time: what a tween eases by unless told.</summary>
    OutQuad,

    /// <summary>Slow at both ends, by the square of the time.</summary>
    InOutQuad,

    /// <summary>Slow at first, by the cube of the time.</summary>
    InCubic,

    /// <summary>Fast at first, slowing by the cube of the time.</summary>
    OutCubic,

    /// <summary>Slow at both ends, by the cube of the time.</summary>
    InOutCubic,

    /// <summary>Slow at first, by the fourth power of the time.</summary>
    InQuart,

    /// <summary>Fast at first, slowing by the fourth power of the time.</summary>
    OutQuart,

    /// <summary>Slow at both ends, by the fourth power of the time.</summary>
    InOutQuart,

    /// <summary>Slow at first, by the fifth power of the time.</summary>
    InQuint,

    /// <summary>Fast at first, slowing by the fifth power of the time.</summary>
    OutQuint,

    /// <summary>Slow at both ends, by the fifth power of the time.</summary>
    InOutQuint,

    /// <summary>Slow at first, along a quarter of a sine.</summary>
    InSine,

    /// <summary>Fast at first, slowing along a quarter of a sine.</summary>
    OutSine,

    /// <summary>Slow at both ends, along half a sine.</summary>
    InOutSine,

    /// <summary>Barely moving, then very fast.</summary>
    InExpo,

    /// <summary>Very fast at first, then barely moving.</summary>
    OutExpo,

    /// <summary>Barely moving at both ends, very fast between.</summary>
    InOutExpo,

    /// <summary>Slow at first, along a quarter of a circle.</summary>
    InCirc,

    /// <summary>Fast at first, slowing along a quarter of a circle.</summary>
    OutCirc,

    /// <summary>Slow at both ends, along two quarters of a circle.</summary>
    InOutCirc,

    /// <summary>Backing off a little before it goes.</summary>
    InBack,

    /// <summary>Going a little past the end, then back to it.</summary>
    OutBack,

    /// <summary>Backing off before it goes, and past the end before it settles.</summary>
    InOutBack,

    /// <summary>Winding up like a spring before it goes.</summary>
    InElastic,

    /// <summary>Springing past the end and back, settling on it.</summary>
    OutElastic,

    /// <summary>Springing at both ends.</summary>
    InOutElastic,

    /// <summary>Bouncing off the start before it goes.</summary>
    InBounce,

    /// <summary>Bouncing on the end, as a dropped ball does.</summary>
    OutBounce,

    /// <summary>Bouncing at both ends.</summary>
    InOutBounce,

    /// <summary>Slow at both ends, by smoothstep.</summary>
    SmoothStep,

    /// <summary>Slow at both ends, more gently, by smootherstep.</summary>
    SmootherStep,
}

/// <summary>How a tween is getting on, or how it ended (<see cref="World.StateOf(TweenId)"/>).</summary>
public enum TweenState
{
    /// <summary>No tween has that id, or it ended too long ago to be remembered.</summary>
    Unknown,

    /// <summary>Waiting for its delay, or moving.</summary>
    Running,

    /// <summary>It got where it was going, or was made to (<see cref="World.CompleteTween(TweenId)"/>).</summary>
    Done,

    /// <summary>It was stopped where it was (<see cref="World.StopTween(TweenId)"/>).</summary>
    Stopped,

    /// <summary>A tween of the same field took its place.</summary>
    Replaced,

    /// <summary>Its entity, or the component it moved, went.</summary>
    Gone,
}

/// <summary>
/// A tween started, as <see cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> gives it: what <see cref="World.StateOf(TweenId)"/> says how it is
/// getting on by, and <see cref="World.StopTween(TweenId)"/> and <see cref="World.CompleteTween(TweenId)"/> take.
/// </summary>
/// <param name="Value">Its id, the world's: never 0.</param>
[ProcessLocal]
public readonly record struct TweenId(ulong Value);

/// <summary>
/// A length of the game's interface: a number and the unit it is in, as an element's style sheet writes one -
/// <c>UiLength.Px(120)</c>, <c>UiLength.Percent(50)</c>. What a tween of a UI element's size or place moves.
/// </summary>
/// <param name="Value">The number.</param>
/// <param name="Unit">What it is a number of.</param>
public readonly record struct UiLength(float Value, LengthUnit Unit)
{
    /// <summary>So many pixels.</summary>
    public static UiLength Px(float value) => new(value, LengthUnit.Px);

    /// <summary>So many hundredths of what the length is measured against.</summary>
    public static UiLength Percent(float value) => new(value, LengthUnit.Percent);

    /// <summary>So many hundredths of the screen's width.</summary>
    public static UiLength Vw(float value) => new(value, LengthUnit.Vw);

    /// <summary>So many hundredths of the screen's height.</summary>
    public static UiLength Vh(float value) => new(value, LengthUnit.Vh);
}

/// <summary>
/// A field of a component a tween moves, typed by the value it holds: <c>Fields.Transform.Translation</c> is a
/// <see cref="Vector3"/>, a sprite's color a <see cref="Color"/>. The engine's are in <see cref="Fields"/>, and a
/// game's build writes its own components' beside them in the game's <c>Fields</c>, so a field that is none, or a
/// value of the wrong type, is a build error.
/// </summary>
/// <typeparam name="T">
/// What it holds: a number (<see cref="float"/>), a <see cref="Vector2"/>, <see cref="Vector3"/> or
/// <see cref="Vector4"/>, a <see cref="Color"/>, a <see cref="Quaternion"/> (a rotation, turned whole) or a
/// <see cref="UiLength"/>.
/// </typeparam>
public sealed class Field<T>
    where T : unmanaged
{
    private Field(string names, int numbers)
    {
        Names = names;
        Numbers = numbers;
    }

    /// <summary>The names a clip's curves give the numbers it holds, one to a line: <c>Transform.translation.x</c>.</summary>
    internal string Names { get; }

    /// <summary>How many numbers a value of it is.</summary>
    internal int Numbers { get; }

    /// <summary>A field of the numbers <paramref name="names"/> names, one to a line, as a clip's curves name them; for the keys the engine and a game's build write.</summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is no value a tween moves.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Field<T> Of(string names)
    {
        ArgumentException.ThrowIfNullOrEmpty(names);
        return new Field<T>(names, Tweening.NumbersOf<T>());
    }

    /// <summary>Its names, as a clip's curves give them.</summary>
    public override string ToString() => Names.Replace('\n', ' ');
}

/// <summary>How many times a tween goes, where it goes on and on.</summary>
public static class Loops
{
    /// <summary>On and on, until it is stopped or its entity goes.</summary>
    public const int Forever = 0;
}

/// <summary>What a tween's values are as numbers, and what its timing is, checked.</summary>
internal static class Tweening
{
    /// <summary>How many numbers a value of <typeparamref name="T"/> is.</summary>
    /// <exception cref="NotSupportedException">It is no value a tween moves.</exception>
    internal static int NumbersOf<T>()
        where T : unmanaged =>
        typeof(T) == typeof(float) || typeof(T) == typeof(UiLength) ? 1
        : typeof(T) == typeof(Vector2) ? 2
        : typeof(T) == typeof(Vector3) ? 3
        : typeof(T) == typeof(Vector4) || typeof(T) == typeof(Color) || typeof(T) == typeof(Quaternion) ? 4
        : throw new NotSupportedException($"A tween moves a number, a vector, a color, a rotation or a UI length, not a {typeof(T).Name}.");

    /// <summary>Writes <paramref name="value"/>'s numbers into <paramref name="into"/>; the unit a UI length is in.</summary>
    internal static LengthUnit Write<T>(T value, Span<float> into)
        where T : unmanaged
    {
        if (typeof(T) == typeof(UiLength))
        {
            UiLength length = Unsafe.As<T, UiLength>(ref value);
            into[0] = length.Value;
            return length.Unit;
        }

        // A float, a vector, a color and a quaternion are their numbers in order: X, Y, Z, W or R, G, B, A.
        MemoryMarshal.Cast<T, float>(new ReadOnlySpan<T>(in value))[..into.Length].CopyTo(into);
        return LengthUnit.Px;
    }

    /// <summary>The flags a tween is sent with: ping-pong, by the real clock, its start given.</summary>
    internal static uint FlagsOf(bool pingPong, bool unscaled, bool from) =>
        (pingPong ? 1u : 0u) | (unscaled ? 2u : 0u) | (from ? 4u : 0u);

    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are not 0 or more, or the loops fewer than 0.</exception>
    internal static void Check(float seconds, float delay, int loops)
    {
        if (!float.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "A tween takes 0 seconds or more.");
        }

        if (!float.IsFinite(delay) || delay < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), delay, "A tween waits 0 seconds or more.");
        }

        if (loops < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(loops), loops, "A tween goes once or more, or on and on (Loops.Forever).");
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Starts a tween of <paramref name="field"/> on <paramref name="entity"/>: from where it is once
    /// <paramref name="delay"/> is over, or from <paramref name="from"/>, to <paramref name="to"/>, over
    /// <paramref name="seconds"/>, by <paramref name="ease"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A tween is data on the entity, which goes with it; it moves after the clips, and after a UI document's style
    /// sheets, so it holds the field while it runs, and what it wrote stays once it ends. What it leaves of a UI
    /// element's style stays over the element's stylesheets, as a style a page's script sets, through a hover or a
    /// class that restyles it, until <see cref="UiElement.ClearStyle{T}(Field{T})"/> gives it back. A new tween of the same
    /// field takes the place of the one running, from where that one left it; the same tween asked for again, as
    /// a game asking every frame does, goes on as it was, so asking again changes nothing and makes nothing.
    /// </para>
    /// <para>
    /// Not from a system, whose frame may be running: there, <see cref="CommandBuffer.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/>. A flow waits for
    /// one with <see cref="GameCode.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// world.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f, ease: Ease.OutCubic);
    /// world.Tween(coin, Fields.Sprite.Color, to: Color.Transparent, seconds: 0.3f);
    /// </code>
    /// </example>
    /// <param name="entity">The entity whose field it moves.</param>
    /// <param name="field">The field, as <c>Fields</c> names it.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="seconds">How long one way takes; 0 goes there at once.</param>
    /// <param name="ease">How it eases.</param>
    /// <param name="delay">How long it waits before it starts, in seconds.</param>
    /// <param name="loops">How many times it goes, each way of a ping-pong one; <see cref="Loops.Forever"/> on and on.</param>
    /// <param name="pingPong">Whether every other time it goes back, from where it went to where it came from.</param>
    /// <param name="unscaled">Whether it moves by the real clock, on while the game is paused or slowed.</param>
    /// <param name="from">Where it starts; null for where the field is once its delay is over.</param>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    /// <exception cref="AbyssException">The entity is gone, does not carry the field's component, or is in a world made without assets.</exception>
    public TweenId Tween<T>(ulong entity, Field<T> field, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(field);
        Tweening.Check(seconds, delay, loops);
        ThrowIfDisposed();
        Span<float> going = stackalloc float[field.Numbers];
        Span<float> coming = stackalloc float[field.Numbers];
        LengthUnit unit = Tweening.Write(to, going);
        if (from is { } start)
        {
            Tweening.Write(start, coming);
        }

        ulong id;
        fixed (float* toPtr = going)
        fixed (float* fromPtr = coming)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_tween_start(
                _handle,
                entity,
                field.Names,
                toPtr,
                (uint)going.Length,
                from is null ? null : fromPtr,
                seconds,
                delay,
                (uint)ease,
                (uint)loops,
                Tweening.FlagsOf(pingPong, unscaled, from: false),
                (uint)unit,
                &id));
        }

        RefreshVersion();
        return new TweenId(id);
    }

    /// <summary>How a tween is getting on, or how it ended.</summary>
    /// <param name="tween">The tween, as <see cref="Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> gave it.</param>
    public TweenState StateOf(TweenId tween)
    {
        ThrowIfDisposed();
        uint state;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_tween_state(_handle, tween.Value, &state));
        return (TweenState)state;
    }

    /// <summary>Stops a tween where it is, which it leaves its field at; whether it was running.</summary>
    /// <param name="tween">The tween, as <see cref="Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> gave it.</param>
    public bool StopTween(TweenId tween)
    {
        ThrowIfDisposed();
        uint stopped;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_tween_stop(_handle, tween.Value, 0, &stopped));
        RefreshVersion();
        return stopped != 0;
    }

    /// <summary>Ends a tween at once where it goes, its field put there; whether it was running.</summary>
    /// <param name="tween">The tween, as <see cref="Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> gave it.</param>
    public bool CompleteTween(TweenId tween)
    {
        ThrowIfDisposed();
        uint stopped;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_tween_stop(_handle, tween.Value, 1, &stopped));
        RefreshVersion();
        return stopped != 0;
    }

    /// <summary>Stops every tween of an entity where each is; how many there were.</summary>
    /// <param name="entity">The entity.</param>
    public int StopTweens(ulong entity)
    {
        ThrowIfDisposed();
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_tween_stop_all(_handle, entity, &count));
        RefreshVersion();
        return (int)count;
    }
}

public abstract partial class GameCode
{
    private static readonly Func<GameWait<bool>, bool> s_tweenEnded = static wait =>
    {
        TweenState state = wait.World.StateOf(new TweenId(wait.Number));
        wait.EndWith(state == TweenState.Done);
        return state != TweenState.Running;
    };

    /// <summary>
    /// Starts a tween as <see cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> does, and waits for it to end: true once it got where it was
    /// going, false once it was stopped, replaced, or its entity went. Awaited one after another in a flow, tweens
    /// play in turn; started first and awaited after, at once.
    /// </summary>
    /// <example>
    /// <code>
    /// await flow.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f);
    /// await flow.Tween(lamp, Fields.PointLight.Intensity, to: 800f, seconds: 0.2f);
    ///
    /// ValueTask&lt;bool&gt; fade = flow.Tween(sign, Fields.Sprite.Color, to: clear, seconds: 0.3f);
    /// await flow.Tween(sign, Fields.Transform.Scale, to: Vector3.Zero, seconds: 0.3f);
    /// await fade;
    /// </code>
    /// </example>
    /// <inheritdoc cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)" path="/param"/>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    /// <exception cref="AbyssException">The entity is gone, does not carry the field's component, or is in a world made without assets.</exception>
    public ValueTask<bool> Tween<T>(ulong entity, Field<T> field, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged =>
        Ended(World.Tween(entity, field, to, seconds, ease, delay, loops, pingPong, unscaled, from));

    /// <summary>
    /// Waits for a tween to end: true once it got where it was going, false once it was stopped, replaced, or its
    /// entity went.
    /// </summary>
    /// <param name="tween">The tween, as <see cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> gave it.</param>
    public ValueTask<bool> Ended(TweenId tween) => WaitFor(s_tweenEnded, number: tween.Value);
}

public sealed partial class CommandBuffer
{
    /// <summary>
    /// Records starting a tween as <see cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/> does, once the buffer is applied: what a system starts one
    /// with. An entity gone by then is skipped, and a tween the engine refuses, a field the entity does not carry, is
    /// said in the log. Needs <see cref="StructuralAccess.AndAnimate"/>.
    /// </summary>
    /// <inheritdoc cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)" path="/param"/>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    public void Tween<T>(ulong entity, Field<T> field, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(field);
        Require(_access.AllowsAnimate, "starting a tween");
        Tweening.Check(seconds, delay, loops);

        int numbers = field.Numbers;
        int names = System.Text.Encoding.UTF8.GetByteCount(field.Names);
        int floats = numbers * sizeof(float) * (from is null ? 1 : 2);
        int start = Reserve(sizeof(ulong) + (8 * sizeof(uint)) + floats + names);
        Span<byte> payload = _data.AsSpan(start);

        Span<float> going = MemoryMarshal.Cast<byte, float>(payload.Slice(sizeof(ulong) + (8 * sizeof(uint)), numbers * sizeof(float)));
        LengthUnit unit = Tweening.Write(to, going);
        if (from is { } coming)
        {
            Tweening.Write(coming, MemoryMarshal.Cast<byte, float>(payload.Slice(sizeof(ulong) + (8 * sizeof(uint)) + (numbers * sizeof(float)), numbers * sizeof(float))));
        }

        BitConverter.TryWriteBytes(payload, entity);
        Span<uint> head = MemoryMarshal.Cast<byte, uint>(payload.Slice(sizeof(ulong), 8 * sizeof(uint)));
        head[0] = BitConverter.SingleToUInt32Bits(seconds);
        head[1] = BitConverter.SingleToUInt32Bits(delay);
        head[2] = (uint)ease;
        head[3] = (uint)loops;
        head[4] = Tweening.FlagsOf(pingPong, unscaled, from is not null);
        head[5] = (uint)unit;
        head[6] = (uint)numbers;
        head[7] = (uint)names;
        System.Text.Encoding.UTF8.GetBytes(field.Names, payload[(sizeof(ulong) + (8 * sizeof(uint)) + floats)..]);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.Tween,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
    }
}
