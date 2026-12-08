using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Abyss.Core;

/// <summary>
/// An entity's position, rotation and scale relative to its parent.
/// </summary>
/// <remarks>
/// <para>
/// A mirror of Bevy's <c>Transform</c>, which is <c>#[repr(Rust)]</c>: <c>glam::Quat</c> is a 16-byte
/// SIMD register, so the compiler moves the quaternion to offset 0 and the struct is 48 bytes aligned
/// to 16, not the 40 aligned to 4 the Rust definition suggests. The fields are in storage order, and
/// <see cref="World.Transform"/> checks every offset against the table the engine got from the Rust
/// compiler, so a Bevy, glam or optimization change that moves a field is a startup error naming it,
/// not a silent misread.
/// </para>
/// <para>
/// The zero value is not the identity: components spawn zeroed, with zero scale and a zero
/// quaternion, so fill a spawn batch with <see cref="Identity"/>.
/// </para>
/// <para>
/// <see cref="GlobalTransform"/> is computed in Bevy's <c>PostUpdate</c>, by
/// <see cref="World.RunBevyFrame"/> or the windowed loop, not by <see cref="Schedule.Run"/>; see
/// <see cref="EngineSystems.ResolveTransforms"/>.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct Transform
{
    /// <summary>
    /// Rotation as a quaternion, in <c>x, y, z, w</c> order, as the SIMD value Bevy stores: what
    /// <see cref="Rotation"/> reads and writes as a <see cref="Quaternion"/>.
    /// </summary>
    /// <remarks>
    /// A SIMD value, as glam's <c>Quat</c> is in Rust, which gives the struct Bevy's size of 48 bytes and its
    /// 16-byte alignment, where a <see cref="Quaternion"/> field would give 40 aligned to 4.
    /// </remarks>
    public Vector128<float> RotationSimd;

    /// <summary>Offset from the parent's origin.</summary>
    public float TranslationX;

    /// <summary>Offset from the parent's origin.</summary>
    public float TranslationY;

    /// <summary>Offset from the parent's origin.</summary>
    public float TranslationZ;

    /// <summary>Scale along the x axis.</summary>
    public float ScaleX;

    /// <summary>Scale along the y axis.</summary>
    public float ScaleY;

    /// <summary>Scale along the z axis.</summary>
    public float ScaleZ;

    /// <summary>Rotation quaternion, x component.</summary>
    public float RotationX
    {
        readonly get => RotationSimd.GetElement(0);
        set => RotationSimd = RotationSimd.WithElement(0, value);
    }

    /// <summary>Rotation quaternion, y component.</summary>
    public float RotationY
    {
        readonly get => RotationSimd.GetElement(1);
        set => RotationSimd = RotationSimd.WithElement(1, value);
    }

    /// <summary>Rotation quaternion, z component.</summary>
    public float RotationZ
    {
        readonly get => RotationSimd.GetElement(2);
        set => RotationSimd = RotationSimd.WithElement(2, value);
    }

    /// <summary>Rotation quaternion, w component.</summary>
    public float RotationW
    {
        readonly get => RotationSimd.GetElement(3);
        set => RotationSimd = RotationSimd.WithElement(3, value);
    }

    /// <summary>Rotation as a quaternion: <see cref="RotationSimd"/> seen as one, at no cost.</summary>
    public Quaternion Rotation
    {
        readonly get => RotationSimd.AsQuaternion();
        set => RotationSimd = value.AsVector128();
    }

    /// <summary>Offset from the parent's origin: <see cref="TranslationX"/>, <see cref="TranslationY"/> and <see cref="TranslationZ"/> as one.</summary>
    public Vector3 Translation
    {
        readonly get => new(TranslationX, TranslationY, TranslationZ);
        set => (TranslationX, TranslationY, TranslationZ) = (value.X, value.Y, value.Z);
    }

    /// <summary>Scale along each axis: <see cref="ScaleX"/>, <see cref="ScaleY"/> and <see cref="ScaleZ"/> as one.</summary>
    public Vector3 Scale
    {
        readonly get => new(ScaleX, ScaleY, ScaleZ);
        set => (ScaleX, ScaleY, ScaleZ) = (value.X, value.Y, value.Z);
    }

    /// <summary>No translation, no rotation, unit scale.</summary>
    public static Transform Identity => new()
    {
        RotationSimd = Vector128.Create(0f, 0f, 0f, 1f),
        ScaleX = 1f,
        ScaleY = 1f,
        ScaleZ = 1f,
    };

    /// <summary>
    /// Checks this mirror against the field table the engine recovered from the Rust compiler.
    /// </summary>
    /// <remarks>
    /// Both sides are measured from real values (Rust's addresses, <see cref="Unsafe.ByteOffset"/> here):
    /// the check is that two compilers agree.
    /// </remarks>
    internal static void CheckMirror(ComponentLayout layout)
    {
        Transform probe = default;
        ref byte origin = ref Unsafe.As<Transform, byte>(ref probe);

        int rotation = EngineMirror.OffsetOf(ref origin, ref Unsafe.As<Vector128<float>, byte>(ref probe.RotationSimd));

        // The lane has to be x, y, z, w in that order - which is glam's choice, not something the
        // shape of a quaternion decides - so all four are checked, not just where it starts.
        EngineMirror.Require(layout, "rotation.x", rotation);
        EngineMirror.Require(layout, "rotation.y", rotation + 4);
        EngineMirror.Require(layout, "rotation.z", rotation + 8);
        EngineMirror.Require(layout, "rotation.w", rotation + 12);

        EngineMirror.Require(layout, "translation.x", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.TranslationX)));
        EngineMirror.Require(layout, "translation.y", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.TranslationY)));
        EngineMirror.Require(layout, "translation.z", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.TranslationZ)));

        EngineMirror.Require(layout, "scale.x", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.ScaleX)));
        EngineMirror.Require(layout, "scale.y", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.ScaleY)));
        EngineMirror.Require(layout, "scale.z", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<float, byte>(ref probe.ScaleZ)));
    }
}

/// <summary>
/// An entity's placement in world space as an affine matrix, which is not the shape of
/// <see cref="Transform"/>.
/// </summary>
/// <remarks>
/// Bevy stores it as <c>Affine3A</c>: three basis vectors and a translation, 64 bytes aligned to 16,
/// cheaper to compose and what the renderer uses. The world position is a field, but the world
/// rotation is not: it is extracted from the axes by <see cref="WorldSpace.Rotation"/> and
/// <see cref="WorldSpace.Scale"/>. Bevy's propagation writes it in <c>PostUpdate</c>, so read it and do
/// not write it. Each lane is a <c>Vec3A</c>, three floats and padding, so the fourth float is
/// meaningless.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct GlobalTransform
{
    /// <summary>The matrix's x basis vector: rotation and scale, x column. Fourth lane is padding.</summary>
    public Vector128<float> AxisX;

    /// <summary>The matrix's y basis vector. Fourth lane is padding.</summary>
    public Vector128<float> AxisY;

    /// <summary>The matrix's z basis vector. Fourth lane is padding.</summary>
    public Vector128<float> AxisZ;

    /// <summary>World-space position. Fourth lane is padding.</summary>
    public Vector128<float> Translation;

    /// <summary>World-space position, x.</summary>
    public readonly float TranslationX => Translation.GetElement(0);

    /// <summary>World-space position, y.</summary>
    public readonly float TranslationY => Translation.GetElement(1);

    /// <summary>World-space position, z.</summary>
    public readonly float TranslationZ => Translation.GetElement(2);

    /// <summary>
    /// Checks this mirror against the field table the engine recovered from the Rust compiler.
    /// </summary>
    /// <remarks>
    /// The names are Rust's path through the type: a tuple struct over an <c>Affine3A</c>, so the tuple
    /// index leads.
    /// </remarks>
    internal static void CheckMirror(ComponentLayout layout)
    {
        GlobalTransform probe = default;
        ref byte origin = ref Unsafe.As<GlobalTransform, byte>(ref probe);

        foreach ((string axis, int offset) in new[]
        {
            ("x_axis", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<Vector128<float>, byte>(ref probe.AxisX))),
            ("y_axis", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<Vector128<float>, byte>(ref probe.AxisY))),
            ("z_axis", EngineMirror.OffsetOf(ref origin, ref Unsafe.As<Vector128<float>, byte>(ref probe.AxisZ))),
        })
        {
            EngineMirror.Require(layout, $"0.matrix3.{axis}.x", offset);
            EngineMirror.Require(layout, $"0.matrix3.{axis}.y", offset + 4);
            EngineMirror.Require(layout, $"0.matrix3.{axis}.z", offset + 8);
        }

        int translation = EngineMirror.OffsetOf(ref origin, ref Unsafe.As<Vector128<float>, byte>(ref probe.Translation));
        EngineMirror.Require(layout, "0.translation.x", translation);
        EngineMirror.Require(layout, "0.translation.y", translation + 4);
        EngineMirror.Require(layout, "0.translation.z", translation + 8);
    }
}

/// <summary>A scene: the entity that represents everything one load built, or one script made.</summary>
/// <remarks>
/// <para>
/// A scene is an entity, named after its file, which it knows, and the world lists every scene
/// (<see cref="World.Scenes"/>). Each entity in it records its scene, and the engine builds the scene's
/// member list from that, so an entity a system spawns into the scene is in it and one that despawns
/// is not, with no list to maintain. A child is always in its parent's scene; see
/// <see cref="CommandBuffer.MoveToScene(ulong, SceneId)"/>.
/// </para>
/// <para>
/// It is never written to a file: an entity id means nothing outside the run that made it, so a saved
/// scene omits it and a load makes a new one.
/// </para>
/// </remarks>
/// <param name="Value">The scene's entity.</param>
[ProcessLocal]
public readonly record struct SceneId(ulong Value)
{
    /// <summary>No scene: what an entity in none is in.</summary>
    public static SceneId None => default;
}

/// <summary>
/// Checking a managed mirror against the layout the engine reported.
/// </summary>
/// <remarks>
/// A mirror bets that the CLR laid a struct out as the Rust compiler laid its counterpart. Bevy's
/// components are <c>#[repr(Rust)]</c>, and <see cref="Transform"/> shows the compiler does move fields;
/// a mirror is still worth it, as a contiguous <see cref="Chunk.GetSpan{T}"/> is an order of magnitude
/// faster than field by field, so it is checked once at bind time from both compilers' answers.
/// </remarks>
internal static class EngineMirror
{
    /// <summary>The byte offset of a field within its containing struct, as the CLR laid it out.</summary>
    internal static int OffsetOf(ref byte origin, ref byte field) =>
        (int)Unsafe.ByteOffset(ref origin, ref field);

    /// <summary>
    /// Requires that the engine describes <paramref name="name"/> as a single float at
    /// <paramref name="offset"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The mirror and the engine disagree.</exception>
    internal static void Require(ComponentLayout layout, string name, int offset)
    {
        if (!layout.Has(name))
        {
            throw new InvalidOperationException(
                $"The engine's '{layout.Component}' describes no field called '{name}', so the " +
                $"managed mirror cannot be checked against it. It describes: " +
                $"{string.Join(", ", layout.Fields.Select(f => f.Name))}.");
        }

        ComponentField described = layout[name];
        if (described.Offset != offset || described.Kind != FieldKind.F32 || described.Count != 1)
        {
            throw new InvalidOperationException(
                $"The engine puts '{layout.Component}.{name}' at byte {described.Offset} as " +
                $"{described.Count}x{described.Kind}, but the managed mirror puts it at byte " +
                $"{offset} as 1xF32. The two compilers no longer agree about this component's " +
                "layout, so reading it through the mirror would misread every entity.");
        }
    }
}

/// <summary>The systems the engine declares itself, by the name they are registered under.</summary>
public static class EngineSystems
{
    /// <summary>
    /// Recomputes every entity's <see cref="GlobalTransform"/> immediately, partway through your schedule.
    /// </summary>
    /// <remarks>
    /// Add it with <see cref="Schedule.AddHosted"/> between a system that writes <see cref="Transform"/> and
    /// one that reads world space, which would otherwise see last frame's values, since propagation runs
    /// in Bevy's <c>PostUpdate</c> after your schedule. A game that runs no Bevy frame, such as a dedicated
    /// server, also resolves world transforms this way. It recomputes every entity from its ancestors
    /// without change detection, so it costs the whole hierarchy each run; <see cref="World.RunBevyFrame"/>'s
    /// pass skips unchanged subtrees, and still runs after this.
    /// </remarks>
    public const string ResolveTransforms = "ResolveTransforms";
}
