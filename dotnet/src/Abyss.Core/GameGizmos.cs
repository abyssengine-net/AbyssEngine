using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One line a game's gizmos drew, as the editor's Scene panel draws it.</summary>
/// <remarks>
/// Laid out as <c>abyss_core::game_gizmos::GizmoSegment</c> is, 60 bytes. Its colors are sRGB, red,
/// green, blue and alpha, as the editor's interface draws in.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GizmoSegment
{
    /// <summary>Where it starts, in the world.</summary>
    public Vector3 From { get; init; }

    /// <summary>Where it ends, in the world.</summary>
    public Vector3 To { get; init; }

    /// <summary>Its color where it starts.</summary>
    public Vector4 FromColor { get; init; }

    /// <summary>Its color where it ends.</summary>
    public Vector4 ToColor { get; init; }

    /// <summary>How wide it is drawn, in pixels.</summary>
    public float Width { get; init; }
}

/// <summary>
/// What a system draws lines with for the editor's Scene panel: the lines, loops, cubes, circles and
/// spheres of Bevy's <c>Gizmos</c>, under the same names, for a game's C#.
/// </summary>
/// <remarks>
/// <para>
/// <b>A system's own.</b> Each system is given one as <see cref="SystemContext.Gizmos"/>, as it is given
/// its own <see cref="CommandBuffer"/>, so systems running at once draw without a lock. What a system
/// draws is kept until it runs again, and the editor draws what every system drew when it last ran:
/// while the game is paused, what it drew before the pause stays on the screen.
/// </para>
/// <para>
/// <b>Kept only in the editor.</b> The schedules the editor runs keep what is drawn
/// (<see cref="Schedule.DrawsGizmos"/>); in a game on its own every call returns at once. A system
/// that does nothing but draw belongs in a plugin marked <see cref="EditorOnlyAttribute"/>, which a game
/// on its own never builds, and which the editor runs whether the game is edited, played or paused.
/// </para>
/// <para>
/// <b>As Bevy's.</b> Each call names its color, a circle is <see cref="DefaultResolution"/> lines
/// unless it is told otherwise, a sphere is a circle round each of its own axes, and a cube is the
/// edges of one a unit across, through the transform given (bevy_gizmos 0.19.1, MIT OR Apache-2.0,
/// <c>src/gizmos.rs:408-414</c>, <c>:429-441</c>, <c>:456-461</c>, <c>:502-515</c>, <c>:530-550</c> and
/// <c>:637-660</c>; <c>src/circles.rs:11-19</c>, <c>:128-141</c>, <c>:207-220</c> and
/// <c>:342-354</c>). Colors are sRGB here, red, green, blue and alpha, as the editor's interface draws
/// in, and every line is <see cref="LineWidth"/> pixels wide, the width Bevy's default group draws at
/// (<c>src/config.rs:270</c>), so a game's C# and its Rust draw alike.
/// </para>
/// </remarks>
public sealed class Gizmos
{
    /// <summary>How many lines a circle is drawn with unless it is told otherwise: Bevy's.</summary>
    public const int DefaultResolution = 32;

    /// <summary>How wide every line is drawn, in pixels: as wide as Bevy's default group draws.</summary>
    public const float LineWidth = 2f;

    private readonly List<GizmoSegment> _lines = [];

    internal Gizmos()
    {
    }

    /// <summary>
    /// Whether what is drawn is kept, for the editor to draw: the schedule's
    /// <see cref="Schedule.DrawsGizmos"/>. Not, and every call returns at once.
    /// </summary>
    public bool Enabled { get; internal set; }

    /// <summary>What was drawn since the system last started running.</summary>
    internal List<GizmoSegment> Lines => _lines;

    /// <summary>Draws a line from <paramref name="start"/> to <paramref name="end"/>.</summary>
    public void Line(Vector3 start, Vector3 end, Vector4 color) => LineGradient(start, end, color, color);

    /// <summary>
    /// Draws a line from <paramref name="start"/> to <paramref name="end"/>, its color going from
    /// <paramref name="startColor"/> to <paramref name="endColor"/> along it.
    /// </summary>
    public void LineGradient(Vector3 start, Vector3 end, Vector4 startColor, Vector4 endColor)
    {
        // Before the check below, so a game on its own refuses what the editor would.
        ParallelBody.ThrowIfInside("Gizmos");
        if (!Enabled)
        {
            return;
        }

        _lines.Add(new GizmoSegment
        {
            From = start,
            To = end,
            FromColor = startColor,
            ToColor = endColor,
            Width = LineWidth,
        });
    }

    /// <summary>Draws a line from <paramref name="start"/> as far and as long as <paramref name="vector"/>.</summary>
    public void Ray(Vector3 start, Vector3 vector, Vector4 color) => Line(start, start + vector, color);

    /// <summary>Draws a line from each of <paramref name="positions"/> to the next.</summary>
    public void Linestrip(ReadOnlySpan<Vector3> positions, Vector4 color)
    {
        for (int i = 1; i < positions.Length; i++)
        {
            Line(positions[i - 1], positions[i], color);
        }
    }

    /// <summary>
    /// Draws a line from each of <paramref name="positions"/> to the next, and from the last back to
    /// the first when there are more than two.
    /// </summary>
    public void Lineloop(ReadOnlySpan<Vector3> positions, Vector4 color)
    {
        Linestrip(positions, color);
        if (positions.Length > 2)
        {
            Line(positions[^1], positions[0], color);
        }
    }

    /// <summary>
    /// Draws the twelve edges of a cube a unit across with its middle where it is, through
    /// <paramref name="transform"/>: moved, turned and scaled by it.
    /// </summary>
    public void Cube(Matrix4x4 transform, Vector4 color)
    {
        if (!Enabled)
        {
            return;
        }

        Span<Vector3> corners = stackalloc Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
            corners[i] = Vector3.Transform(corner, transform);
        }

        // Each corner to the one across each axis from it, once.
        for (int i = 0; i < 8; i++)
        {
            for (int axis = 1; axis < 8; axis <<= 1)
            {
                if ((i & axis) == 0)
                {
                    Line(corners[i], corners[i | axis], color);
                }
            }
        }
    }

    /// <summary>
    /// Draws a circle of <paramref name="radius"/> round <paramref name="position"/>, across the X and
    /// Y axes as <paramref name="rotation"/> turns them, with <paramref name="resolution"/> lines.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is less than three, which is not a circle.</exception>
    public void Circle(Vector3 position, Quaternion rotation, float radius, Vector4 color, int resolution = DefaultResolution)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(resolution, 3);
        if (!Enabled)
        {
            return;
        }

        // From straight up its Y axis round towards its X, as Bevy goes round one.
        Vector3 At(int line)
        {
            float angle = line * MathF.Tau / resolution;
            return position + Vector3.Transform(new Vector3(MathF.Sin(angle), MathF.Cos(angle), 0f) * radius, rotation);
        }

        Vector3 from = At(0);
        for (int line = 1; line <= resolution; line++)
        {
            Vector3 to = At(line);
            Line(from, to, color);
            from = to;
        }
    }

    /// <summary>
    /// Draws a sphere of <paramref name="radius"/> round <paramref name="position"/> as three circles,
    /// one round each of its axes as <paramref name="rotation"/> turns them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is less than three.</exception>
    public void Sphere(Vector3 position, Quaternion rotation, float radius, Vector4 color, int resolution = DefaultResolution)
    {
        // The circle across X and Y turned so that it goes round X, then Y, then Z.
        Circle(position, rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f), radius, color, resolution);
        Circle(position, rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f), radius, color, resolution);
        Circle(position, rotation, radius, color, resolution);
    }
}

/// <summary>
/// The entities the editor has picked, for a game's systems to draw more for; empty in a game on its
/// own.
/// </summary>
/// <remarks>
/// The C# half of <c>abyss_core::game_gizmos::EditorSelection</c>, which a game's Rust reads as a
/// resource: <see cref="World.Select"/> sets both at once, every frame the editor's Scene panel is
/// drawn, so the two halves of a game are told the same. A system reads it as
/// <see cref="SystemContext.Selection"/>. It is set between frames and only read while systems run, so
/// a system reading it on another thread needs no lock.
/// </remarks>
public sealed class EditorSelection
{
    private readonly HashSet<ulong> _lookup = [];
    private ulong[] _picked = [];

    internal EditorSelection()
    {
    }

    /// <summary>What is picked, packed as the engine packs an entity, in the order it was picked.</summary>
    public ReadOnlySpan<ulong> Selected => _picked;

    /// <summary>How many entities are picked.</summary>
    public int Count => _picked.Length;

    /// <summary>Whether nothing is picked.</summary>
    public bool IsEmpty => _picked.Length == 0;

    /// <summary>Whether <paramref name="entity"/> is picked.</summary>
    public bool IsSelected(ulong entity) => _lookup.Contains(entity);

    /// <summary>
    /// Takes <paramref name="picked"/> as what is picked. A new array rather than the old one filled
    /// again, so what <see cref="Selected"/> handed out before still reads as it did.
    /// </summary>
    internal void Set(ReadOnlySpan<ulong> picked)
    {
        if (picked.SequenceEqual(_picked))
        {
            return;
        }

        _picked = picked.ToArray();
        _lookup.Clear();
        foreach (ulong entity in _picked)
        {
            _lookup.Add(entity);
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// What the editor has picked, for the game's C# systems to read as
    /// <see cref="SystemContext.Selection"/>: what <see cref="Select"/> last said, and nothing in a game
    /// on its own.
    /// </summary>
    public EditorSelection Selection { get; } = new();

    /// <summary>
    /// The lines a game's Rust last drew with Bevy's <c>Gizmos</c>, for the editor's Scene panel to
    /// draw. Written into <paramref name="buffer"/>, which is made bigger when it is too small, so a
    /// caller asking every frame asks once a frame.
    /// </summary>
    /// <remarks>See <c>abyss_core::game_gizmos</c>: a group switched off draws nothing, and while the
    /// game is paused what it drew last is kept.</remarks>
    /// <param name="buffer">Where the lines are written; null is a buffer of none.</param>
    /// <returns>How many lines there are, from the start of <paramref name="buffer"/>.</returns>
    public int GameGizmos(ref GizmoSegment[]? buffer)
    {
        ThrowIfDisposed();

        buffer ??= [];
        uint written;
        uint total;

        fixed (GizmoSegment* segments = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_game_gizmos(_handle, segments, (uint)buffer.Length, &written, &total),
                nameof(AbyssFfi.abyss_world_game_gizmos));
        }

        if (total <= buffer.Length)
        {
            return (int)written;
        }

        buffer = new GizmoSegment[total];
        fixed (GizmoSegment* segments = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_game_gizmos(_handle, segments, (uint)buffer.Length, &written, &total),
                nameof(AbyssFfi.abyss_world_game_gizmos));
        }

        return (int)written;
    }

    /// <summary>
    /// Says which entities the editor has picked, for a game's systems to read: its Rust as the
    /// resource <c>EditorSelection</c>, its C# as <see cref="Selection"/>. Those that are not in the
    /// world are left out, and each is said once.
    /// </summary>
    /// <param name="picked">The entities picked, packed as the engine packs them, in the order they were picked.</param>
    /// <param name="kept">Where those that are picked go: those in the world, each once, in that order. As long as <paramref name="picked"/> at least.</param>
    /// <returns>How many of them are picked, from the start of <paramref name="kept"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="kept"/> is shorter than <paramref name="picked"/>.</exception>
    /// <exception cref="AbyssException">One of them is not an entity's bits at all; nothing is said then.</exception>
    public int Select(ReadOnlySpan<ulong> picked, Span<ulong> kept)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfLessThan(kept.Length, picked.Length, nameof(kept));

        uint count;
        fixed (ulong* entities = picked)
        {
            fixed (ulong* into = kept)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_world_select(_handle, entities, (uint)picked.Length, into, &count),
                    nameof(AbyssFfi.abyss_world_select));
            }
        }

        Selection.Set(kept[..(int)count]);
        return (int)count;
    }
}
