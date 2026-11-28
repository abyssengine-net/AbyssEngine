using System.Numerics;
using System.Runtime.Intrinsics;

namespace Abyss.Core;

/// <summary>
/// Where an entity is in the world, how it is turned and how large it is, read out of its
/// <see cref="GlobalTransform"/>.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="GlobalTransform"/> is a matrix, so its rotation and scale are taken apart from its
/// axes the way Bevy's <c>GlobalTransform::to_scale_rotation_translation</c> does it: each axis's
/// length is its scale, and the axes, each made one long, are its rotation. The numbers are glam's,
/// sign included, so C# reads the same rotation the engine draws.
/// </para>
/// <para>
/// <b>A mirrored entity has a negative X scale</b>, whichever axis its own
/// <see cref="Transform"/> mirrors. A matrix only records that it is mirrored, not on which axis, and
/// glam puts the minus on X. An entity scaled (1, -1, 1) reads back as (-1, 1, 1) turned half round
/// Z, which places every point in the same spot.
/// </para>
/// <para>
/// <b>Under a parent scaled unevenly</b>, a turned child's axes are no longer square to each other,
/// and no rotation and scale make them exactly. The rotation is then a close one, as Bevy's is.
/// </para>
/// <para>
/// An axis with no length, as a scale of 0 makes, is taken as square to the other two, so a
/// flattened entity still reads as turned. With two or three of them there is nothing to read the
/// rotation from, and it is the identity.
/// </para>
/// </remarks>
public static class WorldSpace
{
    /// <summary>
    /// Shorter than this part of the longest axis, an axis counts as having no length: what is left
    /// of a scale of 0 after turning is rounding, around a billionth, which as a direction points
    /// anywhere. A square frame rebuilt from the other two turns the same, so the bar can be high.
    /// </summary>
    private const float Flat = 1e-6f;

    /// <summary>Where an entity is in the world.</summary>
    /// <param name="placed">Its world transform.</param>
    public static Vector3 Position(in GlobalTransform placed) => placed.Translation.AsVector3();

    /// <summary>How an entity is turned in the world.</summary>
    /// <param name="placed">Its world transform.</param>
    public static Quaternion Rotation(in GlobalTransform placed)
    {
        Decompose(placed, out _, out Quaternion rotation, out _);
        return rotation;
    }

    /// <summary>How large an entity is along each of its axes in the world, X negative where it is mirrored.</summary>
    /// <param name="placed">Its world transform.</param>
    public static Vector3 Scale(in GlobalTransform placed)
    {
        Decompose(placed, out Vector3 scale, out _, out _);
        return scale;
    }

    /// <summary>
    /// Takes a world transform apart into its scale, rotation and position. Scaling, then turning,
    /// then moving by them places every point where the transform does.
    /// </summary>
    /// <param name="placed">The world transform.</param>
    /// <param name="scale">How large it is along each of its axes, X negative where it is mirrored.</param>
    /// <param name="rotation">How it is turned.</param>
    /// <param name="position">Where it is.</param>
    public static void Decompose(in GlobalTransform placed, out Vector3 scale, out Quaternion rotation, out Vector3 position)
    {
        Vector3 x = placed.AxisX.AsVector3();
        Vector3 y = placed.AxisY.AsVector3();
        Vector3 z = placed.AxisZ.AsVector3();
        position = placed.Translation.AsVector3();

        // The minus on X for a negative determinant is glam's: glam 0.32.1, MIT OR Apache-2.0,
        // src/f32/affine3a.rs:305-328, to_scale_rotation_translation.
        float mirrored = Vector3.Dot(Vector3.Cross(x, y), z) < 0f ? -1f : 1f;
        scale = new Vector3(x.Length() * mirrored, y.Length(), z.Length());
        rotation = Turn(x, y, z, scale);
    }

    /// <summary>The rotation of three axes, each divided by its length in <paramref name="scale"/>; one may have none.</summary>
    private static Quaternion Turn(Vector3 x, Vector3 y, Vector3 z, Vector3 scale)
    {
        float longest = MathF.Max(MathF.Abs(scale.X), MathF.Max(scale.Y, scale.Z));
        bool hasX = MathF.Abs(scale.X) > longest * Flat;
        bool hasY = scale.Y > longest * Flat;
        bool hasZ = scale.Z > longest * Flat;

        Vector3 right = hasX ? x / scale.X : Vector3.Zero;
        Vector3 up = hasY ? y / scale.Y : Vector3.Zero;
        Vector3 back = hasZ ? z / scale.Z : Vector3.Zero;

        if (!hasX)
        {
            right = Vector3.Cross(up, back);
        }
        else if (!hasY)
        {
            up = Vector3.Cross(back, right);
        }
        else if (!hasZ)
        {
            back = Vector3.Cross(right, up);
        }

        // Two missing axes leave the cross of nothing, and two that lie along each other the same.
        float shortest = MathF.Min(right.Length(), MathF.Min(up.Length(), back.Length()));
        if (!(shortest > Flat))
        {
            return Quaternion.Identity;
        }

        return Quaternion.Normalize(FromAxes(Vector3.Normalize(right), Vector3.Normalize(up), Vector3.Normalize(back)));
    }

    /// <summary>
    /// The rotation that turns the world's axes onto three square ones, by glam's branches, so the
    /// sign it picks between a quaternion and its negative is glam's.
    /// </summary>
    /// <remarks>glam 0.32.1, MIT OR Apache-2.0, <c>src/f32/sse2/quat.rs:208-265</c>, <c>from_rotation_axes</c>.</remarks>
    private static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
    {
        (float m00, float m01, float m02) = (x.X, x.Y, x.Z);
        (float m10, float m11, float m12) = (y.X, y.Y, y.Z);
        (float m20, float m21, float m22) = (z.X, z.Y, z.Z);

        if (m22 <= 0f)
        {
            float dif10 = m11 - m00;
            float omm22 = 1f - m22;
            if (dif10 <= 0f)
            {
                float fourXSquared = omm22 - dif10;
                float inverse = 0.5f / MathF.Sqrt(fourXSquared);
                return new Quaternion(fourXSquared * inverse, (m01 + m10) * inverse, (m02 + m20) * inverse, (m12 - m21) * inverse);
            }

            float fourYSquared = omm22 + dif10;
            float inverseY = 0.5f / MathF.Sqrt(fourYSquared);
            return new Quaternion((m01 + m10) * inverseY, fourYSquared * inverseY, (m12 + m21) * inverseY, (m20 - m02) * inverseY);
        }

        float sum10 = m11 + m00;
        float opm22 = 1f + m22;
        if (sum10 <= 0f)
        {
            float fourZSquared = opm22 - sum10;
            float inverseZ = 0.5f / MathF.Sqrt(fourZSquared);
            return new Quaternion((m02 + m20) * inverseZ, (m12 + m21) * inverseZ, fourZSquared * inverseZ, (m01 - m10) * inverseZ);
        }

        float fourWSquared = opm22 + sum10;
        float inverseW = 0.5f / MathF.Sqrt(fourWSquared);
        return new Quaternion((m12 - m21) * inverseW, (m20 - m02) * inverseW, (m01 - m10) * inverseW, fourWSquared * inverseW);
    }
}
