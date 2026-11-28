using System.Numerics;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A rotation as three angles in degrees, and back: what a person reads and types in place of a
/// quaternion.
/// </summary>
/// <remarks>
/// <para>
/// <b>The order.</b> The rotation is about Z, then X, then Y, each about the axes as they stand in
/// the world. As a product it is <c>Ry * Rx * Rz</c>, which is glam's <c>EulerRot::YXZ</c> and
/// <see cref="Quaternion.CreateFromYawPitchRoll"/>.
/// </para>
/// <para>
/// <b>Three angles are not one rotation.</b> A rotation has many sets of angles - 190 about Y is
/// -170 - and at +/-90 about X the other two turn about the same axis and only their difference
/// counts. Reading angles back out of a quaternion therefore gives <i>a</i> set, not the one that
/// was typed; see <see cref="AnglesRow"/> for how the inspector keeps what somebody typed.
/// </para>
/// </remarks>
public static class EulerAngles
{
    /// <summary>How close two rotations have to be to count as the same one, as 1 - |dot(q1, q2)|.</summary>
    /// <remarks>
    /// A quaternion that has been through an <c>f32</c> differs from the one it came from in the
    /// seventh digit, which puts this measure near 1e-7; ten times that is still far below a
    /// hundredth of a degree.
    /// </remarks>
    public const double SameRotation = 1e-6;

    /// <summary>The rotation three angles make, as the engine stores it: x, y, z and w.</summary>
    /// <param name="degrees">About X, about Y and about Z, in degrees.</param>
    public static (double X, double Y, double Z, double W) ToQuaternion(ReadOnlySpan<double> degrees)
    {
        double x = Radians(degrees[0]) / 2d;
        double y = Radians(degrees[1]) / 2d;
        double z = Radians(degrees[2]) / 2d;

        (double sx, double cx) = Math.SinCos(x);
        (double sy, double cy) = Math.SinCos(y);
        (double sz, double cz) = Math.SinCos(z);

        // qy * qx * qz, written out.
        return (
            (cy * sx * cz) + (sy * cx * sz),
            (sy * cx * cz) - (cy * sx * sz),
            (cy * cx * sz) - (sy * sx * cz),
            (cy * cx * cz) + (sy * sx * sz));
    }

    /// <summary>
    /// A set of angles, in degrees, that makes a rotation - each in (-180, 180], and about X in
    /// [-90, 90].
    /// </summary>
    /// <remarks>
    /// From the rotation's matrix: for <c>Ry * Rx * Rz</c>, row 1 column 2 is -sin x, and the
    /// other two angles come from the pairs that carry cos x as a common factor. Where cos x is
    /// nothing - straight up or straight down - Z is put at zero and Y takes the whole of the
    /// turn. The quaternion need not be normalized.
    /// </remarks>
    public static (double X, double Y, double Z) FromQuaternion(double qx, double qy, double qz, double qw)
    {
        double length = Math.Sqrt((qx * qx) + (qy * qy) + (qz * qz) + (qw * qw));
        if (length == 0d)
        {
            return (0d, 0d, 0d);
        }

        qx /= length;
        qy /= length;
        qz /= length;
        qw /= length;

        double m00 = 1d - (2d * ((qy * qy) + (qz * qz)));
        double m02 = 2d * ((qx * qz) + (qy * qw));
        double m10 = 2d * ((qx * qy) + (qz * qw));
        double m11 = 1d - (2d * ((qx * qx) + (qz * qz)));
        double m12 = 2d * ((qy * qz) - (qx * qw));
        double m20 = 2d * ((qx * qz) - (qy * qw));
        double m22 = 1d - (2d * ((qx * qx) + (qy * qy)));

        double sinX = Math.Clamp(-m12, -1d, 1d);
        double x = Math.Asin(sinX);

        double y;
        double z;

        if (Math.Abs(sinX) < 1d - 1e-9)
        {
            y = Math.Atan2(m02, m22);
            z = Math.Atan2(m10, m11);
        }
        else
        {
            y = Math.Atan2(-m20, m00);
            z = 0d;
        }

        return (Tidy(Degrees(x)), Tidy(Degrees(y)), Tidy(Degrees(z)));
    }

    /// <summary>Whether two quaternions are the same rotation - which <c>q</c> and <c>-q</c> are.</summary>
    public static bool Same(
        (double X, double Y, double Z, double W) a,
        (double X, double Y, double Z, double W) b)
    {
        double la = Math.Sqrt((a.X * a.X) + (a.Y * a.Y) + (a.Z * a.Z) + (a.W * a.W));
        double lb = Math.Sqrt((b.X * b.X) + (b.Y * b.Y) + (b.Z * b.Z) + (b.W * b.W));

        if (la == 0d || lb == 0d)
        {
            return la == lb;
        }

        double dot = ((a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W)) / (la * lb);
        return 1d - Math.Abs(dot) < SameRotation;
    }

    private static double Radians(double degrees) => degrees * (Math.PI / 180d);

    private static double Degrees(double radians) => radians * (180d / Math.PI);

    /// <summary>
    /// Four decimal places, no negative zero, and 180 rather than -180: what a person should see
    /// of a number that came out of a <c>f32</c> as 29.999998.
    /// </summary>
    private static double Tidy(double degrees)
    {
        double rounded = Math.Round(degrees, 4);
        return rounded == -180d ? 180d : rounded == 0d ? 0d : rounded;
    }
}
