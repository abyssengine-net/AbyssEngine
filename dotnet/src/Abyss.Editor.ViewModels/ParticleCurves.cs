using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A particle curve's and gradient's value along them, as the engine works them out: a curve
/// monotone between its keys, as Fritsch and Carlson give one, and a gradient mixed in linear light.
/// What the Inspector draws them as.
/// </summary>
public static class ParticleCurves
{
    /// <summary>What a curve of <paramref name="keys"/> is <paramref name="t"/> of the way along; nothing for none.</summary>
    public static float At(IReadOnlyList<ParticleKey> keys, float t)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return 0f;
        }

        if (t <= keys[0].Time)
        {
            return keys[0].Value;
        }

        if (t >= keys[^1].Time)
        {
            return keys[^1].Value;
        }

        int after = 1;
        while (after < keys.Count - 1 && keys[after].Time <= t)
        {
            after++;
        }

        (ParticleKey from, ParticleKey to) = (keys[after - 1], keys[after]);
        float span = to.Time - from.Time;
        if (span <= float.Epsilon)
        {
            return to.Value;
        }

        if (from.Mode == ParticleKeyMode.Constant)
        {
            return from.Value;
        }

        float m0 = SlopeOut(keys, after - 1);
        float w0 = WeightOut(keys, after - 1);
        float m1 = SlopeIn(keys, after);
        float w1 = WeightIn(keys, after);
        float s = (t - from.Time) / span;
        if (MathF.Abs(w0 - ParticleKey.Third) < 1e-4f && MathF.Abs(w1 - ParticleKey.Third) < 1e-4f)
        {
            float s2 = s * s;
            float s3 = s2 * s;
            return (((2f * s3) - (3f * s2) + 1f) * from.Value) + ((s3 - (2f * s2) + s) * m0 * span) + (((-2f * s3) + (3f * s2)) * to.Value) + ((s3 - s2) * m1 * span);
        }

        float u = Along(w0, 1f - w1, s);
        return Bezier(from.Value, from.Value + (m0 * w0 * span), to.Value - (m1 * w1 * span), to.Value, u);
    }

    /// <summary>
    /// The curve <paramref name="keys"/> as it is on a grid from <paramref name="from"/> made to go
    /// <paramref name="to"/>: each key where it was on the grid, its value moved and its slopes steepened
    /// or eased with it, so it is the same shape between the new bottom and top. Times and weights are
    /// shares of the way along and keep.
    /// </summary>
    public static IReadOnlyList<ParticleKey> Rescaled(IReadOnlyList<ParticleKey> keys, (float Bottom, float Top) from, (float Bottom, float Top) to)
    {
        ArgumentNullException.ThrowIfNull(keys);
        float was = from.Top - from.Bottom;
        if (MathF.Abs(was) <= float.Epsilon)
        {
            return keys;
        }

        float scale = (to.Top - to.Bottom) / was;
        return [.. keys.Select(key => key with
        {
            Value = to.Bottom + ((key.Value - from.Bottom) * scale),
            InSlope = key.InSlope * scale,
            OutSlope = key.OutSlope * scale,
        })];
    }

    /// <summary>The slope a curve leaves its key <paramref name="at"/> with, as its mode works it out.</summary>
    public static float SlopeOut(IReadOnlyList<ParticleKey> keys, int at)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys[at].Mode switch
        {
            ParticleKeyMode.Auto => Monotone(keys, at),
            ParticleKeyMode.Free or ParticleKeyMode.Broken => keys[at].OutSlope,
            ParticleKeyMode.Linear => Secant(keys, at),
            _ => 0f,
        };
    }

    /// <summary>The slope a curve reaches its key <paramref name="at"/> with, as its mode works it out.</summary>
    public static float SlopeIn(IReadOnlyList<ParticleKey> keys, int at)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys[at].Mode switch
        {
            ParticleKeyMode.Auto => Monotone(keys, at),
            ParticleKeyMode.Linear => at > 0 ? Secant(keys, at - 1) : 0f,
            _ => keys[at].InSlope,
        };
    }

    /// <summary>How far key <paramref name="at"/>'s handle out reaches, as a share of the way to the next.</summary>
    public static float WeightOut(IReadOnlyList<ParticleKey> keys, int at)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys[at].Mode is ParticleKeyMode.Free or ParticleKeyMode.Broken ? Math.Clamp(keys[at].OutWeight, LeastWeight, 1f) : ParticleKey.Third;
    }

    /// <summary>How far key <paramref name="at"/>'s handle in reaches, as a share of the way to the one before.</summary>
    public static float WeightIn(IReadOnlyList<ParticleKey> keys, int at)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys[at].Mode is ParticleKeyMode.Free or ParticleKeyMode.Broken or ParticleKeyMode.Constant ? Math.Clamp(keys[at].InWeight, LeastWeight, 1f) : ParticleKey.Third;
    }

    /// <summary>The least a handle's weight may be, as the engine holds it.</summary>
    public const float LeastWeight = 0.01f;

    /// <summary>Fritsch and Carlson's slope at a key: flat at a peak, a trough or an end, otherwise the mean of the two either side, held to three times the steeper.</summary>
    private static float Monotone(IReadOnlyList<ParticleKey> keys, int at)
    {
        if (at == 0 || at + 1 >= keys.Count)
        {
            return 0f;
        }

        float before = Secant(keys, at - 1);
        float after = Secant(keys, at);
        if (before * after <= 0f)
        {
            return 0f;
        }

        float most = 3f * MathF.Min(MathF.Abs(before), MathF.Abs(after));
        return Math.Clamp((before + after) / 2f, -most, most);
    }

    private static float Secant(IReadOnlyList<ParticleKey> keys, int from)
    {
        if (from + 1 >= keys.Count)
        {
            return 0f;
        }

        float span = keys[from + 1].Time - keys[from].Time;
        return span <= float.Epsilon ? 0f : (keys[from + 1].Value - keys[from].Value) / span;
    }

    private static float Bezier(float p0, float p1, float p2, float p3, float u)
    {
        float v = 1f - u;
        return (v * v * v * p0) + (3f * v * v * u * p1) + (3f * v * u * u * p2) + (u * u * u * p3);
    }

    /// <summary>Where along a Bézier whose time is 0, <paramref name="x1"/>, <paramref name="x2"/>, 1 its time is <paramref name="s"/>, as the engine finds it.</summary>
    private static float Along(float x1, float x2, float s)
    {
        float low = 0f;
        float high = 1f;
        float u = s;
        for (int step = 0; step < 12; step++)
        {
            float x = Bezier(0f, x1, x2, 1f, u) - s;
            if (MathF.Abs(x) < 1e-6f)
            {
                return u;
            }

            if (x > 0f)
            {
                high = u;
            }
            else
            {
                low = u;
            }

            float v = 1f - u;
            float slope = (3f * v * v * x1) + (6f * v * u * (x2 - x1)) + (3f * u * u * (1f - x2));
            float next = MathF.Abs(slope) > 1e-6f ? u - (x / slope) : float.NaN;
            u = next > low && next < high ? next : (low + high) / 2f;
        }

        return u;
    }

    /// <summary>
    /// The color a gradient of <paramref name="keys"/> is <paramref name="t"/> of the way along, sRGB
    /// and alpha, mixed in linear light; white for none.
    /// </summary>
    public static Vector4 At(IReadOnlyList<GradientKey> keys, float t)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return Vector4.One;
        }

        if (t <= keys[0].Time)
        {
            return keys[0].Color;
        }

        if (t >= keys[^1].Time)
        {
            return keys[^1].Color;
        }

        int after = 1;
        while (after < keys.Count - 1 && keys[after].Time <= t)
        {
            after++;
        }

        (GradientKey from, GradientKey to) = (keys[after - 1], keys[after]);
        float span = to.Time - from.Time;
        float share = span <= float.Epsilon ? 1f : (t - from.Time) / span;
        Vector4 linear = Vector4.Lerp(Linear(from.Color), Linear(to.Color), share);
        return new Vector4(Gamma(linear.X), Gamma(linear.Y), Gamma(linear.Z), linear.W);
    }

    private static Vector4 Linear(Vector4 color) => new(Ungamma(color.X), Ungamma(color.Y), Ungamma(color.Z), color.W);

    private static float Ungamma(float encoded) =>
        encoded <= 0.04045f ? encoded / 12.92f : MathF.Pow((encoded + 0.055f) / 1.055f, 2.4f);

    private static float Gamma(float linear) =>
        linear <= 0.0031308f ? linear * 12.92f : (1.055f * MathF.Pow(linear, 1f / 2.4f)) - 0.055f;
}
