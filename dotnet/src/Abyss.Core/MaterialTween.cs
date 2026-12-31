using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What a tween of a material's value moves it as.</summary>
internal static class MaterialTweening
{
    /// <summary>How many numbers a value of <typeparamref name="T"/> is.</summary>
    /// <exception cref="NotSupportedException">It is no value a tween of a material moves.</exception>
    internal static int NumbersOf<T>()
        where T : unmanaged =>
        typeof(T) == typeof(Matrix4x4)
            ? throw new NotSupportedException("A tween moves a material's number, vector or color, not a matrix.")
            : ShaderParameters.WordsOf<T>();

    /// <summary>
    /// Writes <paramref name="value"/>'s numbers into <paramref name="into"/>: a whole number as the number it is, a
    /// color linear, as the material holds it.
    /// </summary>
    internal static void Write<T>(T value, Span<float> into)
        where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            into[0] = Unsafe.As<T, int>(ref value);
        }
        else if (typeof(T) == typeof(uint))
        {
            into[0] = Unsafe.As<T, uint>(ref value);
        }
        else if (typeof(T) == typeof(Color))
        {
            Vector4 linear = Unsafe.As<T, Color>(ref value).ToLinear();
            MemoryMarshal.Cast<Vector4, float>(new ReadOnlySpan<Vector4>(in linear)).CopyTo(into);
        }
        else
        {
            // A float and a vector are their numbers in order: X, Y, Z, W.
            MemoryMarshal.Cast<T, float>(new ReadOnlySpan<T>(in value))[..into.Length].CopyTo(into);
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Starts a tween of a material's value: from what it holds once <paramref name="delay"/> is over, or from
    /// <paramref name="from"/>, to <paramref name="to"/>, over <paramref name="seconds"/>, by <paramref name="ease"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The material itself changes, for everything drawn with it: to tween one entity's alone, give it a copy first
    /// with <see cref="CopyMaterial"/>. A value of a game's shader is named by the key the build writes for it,
    /// <c>Shaders.Glow.Speed</c>; one of Bevy's own surface by <c>Shaders.Standard</c>'s. A whole number moves through
    /// the numbers between and is rounded.
    /// </para>
    /// <para>
    /// A new tween of the same value of the same material takes the place of the one running; the same tween asked
    /// for again goes on as it was. Played in the editor, Stop puts the material back as it was: see
    /// <see cref="SnapshotForPlay"/>. From a system, <see cref="CommandBuffer.Tween{T}(MaterialId, ShaderParameter{T}, T, float, Ease, float, int, bool, bool, T?)"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// world.Tween(glow, Shaders.Glow.Speed, to: 6f, seconds: 0.5f);
    /// world.Tween(coin, Shaders.Standard.Color, to: Color.Hex("#FFCC00"), seconds: 0.3f);
    /// </code>
    /// </example>
    /// <param name="material">The material whose value it moves.</param>
    /// <param name="value">The value, by its key.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="seconds">How long one way takes; 0 goes there at once.</param>
    /// <param name="ease">How it eases.</param>
    /// <param name="delay">How long it waits before it starts, in seconds.</param>
    /// <param name="loops">How many times it goes, each way of a ping-pong one; <see cref="Loops.Forever"/> on and on.</param>
    /// <param name="pingPong">Whether every other time it goes back, from where it went to where it came from.</param>
    /// <param name="unscaled">Whether it moves by the real clock, on while the game is paused or slowed.</param>
    /// <param name="from">Where it starts; null for what the material holds once its delay is over.</param>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    /// <exception cref="NotSupportedException">The value is a matrix, which a tween does not move.</exception>
    /// <exception cref="AbyssException">The material is gone, or has no such value: a key of another shader's.</exception>
    public TweenId Tween<T>(MaterialId material, ShaderParameter<T> value, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(value);
        Tweening.Check(seconds, delay, loops);
        ThrowIfDisposed();
        int numbers = MaterialTweening.NumbersOf<T>();
        Span<float> going = stackalloc float[numbers];
        Span<float> coming = stackalloc float[numbers];
        MaterialTweening.Write(to, going);
        if (from is { } start)
        {
            MaterialTweening.Write(start, coming);
        }

        ulong id;
        fixed (float* toPtr = going)
        fixed (float* fromPtr = coming)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_tween_start(
                _handle,
                material.Value,
                value.Name,
                toPtr,
                (uint)numbers,
                from is null ? null : fromPtr,
                seconds,
                delay,
                (uint)ease,
                (uint)loops,
                Tweening.FlagsOf(pingPong, unscaled, from: false),
                &id));
        }

        return new TweenId(id);
    }

    /// <summary>Stops every tween of a material's values where each is; how many there were.</summary>
    /// <param name="material">The material.</param>
    public int StopTweens(MaterialId material)
    {
        ThrowIfDisposed();
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_tweens_stop(_handle, material.Value, &count));
        return (int)count;
    }
}

public abstract partial class GameCode
{
    /// <summary>
    /// Starts a tween of a material's value as <see cref="World.Tween{T}(MaterialId, ShaderParameter{T}, T, float, Ease, float, int, bool, bool, T?)"/>
    /// does, and waits for it to end: true once it got where it was going, false once it was stopped, replaced, or
    /// its material went.
    /// </summary>
    /// <example>
    /// <code>
    /// await flow.Tween(lamp, Shaders.Standard.Emissive, to: new Color(2f, 1.6f, 0.8f), seconds: 0.2f);
    /// </code>
    /// </example>
    /// <inheritdoc cref="World.Tween{T}(MaterialId, ShaderParameter{T}, T, float, Ease, float, int, bool, bool, T?)" path="/param"/>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    /// <exception cref="NotSupportedException">The value is a matrix, which a tween does not move.</exception>
    /// <exception cref="AbyssException">The material is gone, or has no such value: a key of another shader's.</exception>
    public ValueTask<bool> Tween<T>(MaterialId material, ShaderParameter<T> value, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged =>
        Ended(World.Tween(material, value, to, seconds, ease, delay, loops, pingPong, unscaled, from));
}

public sealed partial class CommandBuffer
{
    /// <summary>
    /// Records starting a tween of a material's value as <see cref="World.Tween{T}(MaterialId, ShaderParameter{T}, T, float, Ease, float, int, bool, bool, T?)"/>
    /// does, once the buffer is applied. A material gone by then is skipped, and a tween the engine refuses, a value
    /// the material does not have, is said in the log. Needs <see cref="StructuralAccess.AndAnimate"/>.
    /// </summary>
    /// <inheritdoc cref="World.Tween{T}(MaterialId, ShaderParameter{T}, T, float, Ease, float, int, bool, bool, T?)" path="/param"/>
    /// <exception cref="ArgumentOutOfRangeException">The seconds or the delay are less than 0 or not numbers, or the loops less than 0.</exception>
    /// <exception cref="NotSupportedException">The value is a matrix, which a tween does not move.</exception>
    public void Tween<T>(MaterialId material, ShaderParameter<T> value, T to, float seconds, Ease ease = Ease.OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(value);
        Require(_access.AllowsAnimate, "starting a tween");
        Tweening.Check(seconds, delay, loops);

        int numbers = MaterialTweening.NumbersOf<T>();
        int names = System.Text.Encoding.UTF8.GetByteCount(value.Name);
        int floats = numbers * sizeof(float) * (from is null ? 1 : 2);
        int head = sizeof(ulong) + (8 * sizeof(uint));
        int start = Reserve(head + floats + names);
        Span<byte> payload = _data.AsSpan(start);

        MaterialTweening.Write(to, MemoryMarshal.Cast<byte, float>(payload.Slice(head, numbers * sizeof(float))));
        if (from is { } coming)
        {
            MaterialTweening.Write(coming, MemoryMarshal.Cast<byte, float>(payload.Slice(head + (numbers * sizeof(float)), numbers * sizeof(float))));
        }

        BitConverter.TryWriteBytes(payload, material.Value);
        Span<uint> words = MemoryMarshal.Cast<byte, uint>(payload.Slice(sizeof(ulong), 8 * sizeof(uint)));
        words[0] = BitConverter.SingleToUInt32Bits(seconds);
        words[1] = BitConverter.SingleToUInt32Bits(delay);
        words[2] = (uint)ease;
        words[3] = (uint)loops;
        words[4] = Tweening.FlagsOf(pingPong, unscaled, from is not null);
        words[5] = 0;
        words[6] = (uint)numbers;
        words[7] = (uint)names;
        System.Text.Encoding.UTF8.GetBytes(value.Name, payload[(head + floats)..]);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.MaterialTween,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
    }
}
