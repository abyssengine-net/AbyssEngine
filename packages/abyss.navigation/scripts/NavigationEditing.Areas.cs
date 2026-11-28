using System.Numerics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <remarks>
/// Areas and links in the editor: an Area picked by name, as Project Settings > Navigation names
/// them, an agent's Area Mask ticked by name; Edit Link moving a link's ends in the Scene, Edit Volume
/// a box's faces; and the links and boxes of what is picked drawn there, every one while the
/// Navigation window shows the navmeshes.
/// </remarks>
public sealed partial class NavigationEditing
{
    /// <summary>What the Inspector's button on a link reads.</summary>
    public const string EditLink = "Edit Link";

    /// <summary>What the Inspector's button on a box reads.</summary>
    public const string EditVolume = "Edit Volume";

    /// <summary>What a link of Walkable is drawn in: a light cyan, #5CD6FF, apart from the navmesh's blue.</summary>
    internal static readonly Vector4 LinkColor = new(0.36f, 0.84f, 1f, 1f);

    /// <summary>What a box cutting the floor out is drawn in: a red, #FF5A5A.</summary>
    internal static readonly Vector4 NotWalkableColor = new(1f, 0.35f, 0.35f, 1f);

    /// <summary>The smallest a box is made by its handles, in meters.</summary>
    private const float Least = 0.001f;

    /// <summary>How many lines an arc of a link is drawn with.</summary>
    private const int ArcSteps = 16;

    /// <summary>Every area's name by its place, as an Area offers them.</summary>
    internal static IReadOnlyList<string> AreaNames(World world) => world.Settings<NavigationSettings>().AreaNames();

    /// <summary>The areas an agent's mask ticks, a bit each: every one but Not Walkable, Walkable first.</summary>
    internal static IReadOnlyList<string> MaskNames(World world) =>
        [.. AreaNames(world).Where((_, place) => place != NavigationSettings.NotWalkable)];

    /// <summary>What an area is drawn in: its own color, the navmesh's blue for Walkable, red for Not Walkable.</summary>
    internal static Vector4 ColorOf(in NavigationSettings settings, int area) => area switch
    {
        NavigationSettings.Walkable => Outline,
        NavigationSettings.NotWalkable => NotWalkableColor,
        _ => settings.AreaColor(area) is { } own ? own with { W = 1f } : Outline,
    };

    private void BuildAreas(Schedule schedule)
    {
        World world = schedule.World;
        schedule.ChoicesInEditor<NavMeshLink3D>(nameof(NavMeshLink3D.Area), AreaNames);
        schedule.ChoicesInEditor<NavMeshModifier3D>(nameof(NavMeshModifier3D.Area), AreaNames);
        schedule.ChoicesInEditor<NavMeshModifierVolume3D>(nameof(NavMeshModifierVolume3D.Area), AreaNames);
        schedule.MaskInEditor<NavMeshAgent3D>(nameof(NavMeshAgent3D.AreaMask), MaskNames);

        schedule.EditInScene(
            EditLink,
            static (World _, ulong _, in NavMeshLink3D link, SceneEditHandles handles) =>
            {
                handles.Color = LinkColor;
                handles.Point(link.Start);
                handles.Point(link.End);
            },
            static (World _, ulong _, ref NavMeshLink3D link, in SceneEdit edit) =>
            {
                if (edit.Kind != SceneEditKind.PointMoved)
                {
                    return;
                }

                if (edit.Index == 0)
                {
                    link.Start = edit.Point;
                }
                else if (edit.Index == 1)
                {
                    link.End = edit.Point;
                }
            });
        schedule.EditInScene(
            EditVolume,
            (World editing, ulong _, in NavMeshModifierVolume3D box, SceneEditHandles handles) => Faces(handles, box.Size, box.Center, ColorOf(editing.Settings<NavigationSettings>(), box.Area)),
            static (World _, ulong _, ref NavMeshModifierVolume3D box, in SceneEdit edit) => (box.Size, box.Center) = Face(box.Size, box.Center, edit));

        // Drawn as gizmos, the Scene panel's alone.
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        schedule.Add("NavMesh link drawing", [world.Component<NavMeshLink3D>().Read(), global.Read()], context => ShowLinks(world, context));
        schedule.Add("NavMesh volume drawing", [world.Component<NavMeshModifierVolume3D>().Read(), global.Read()], context => ShowVolumes(world, context));
    }

    /// <summary>
    /// Draws each link picked, or every one while the window is open with Show Nav Mesh: from its start
    /// to its end, in an arc where they differ in height, a ring at each end the first agent type
    /// wide, a line across each as wide as it is, and an arrowhead at its end where it goes one way.
    /// </summary>
    private void ShowLinks(World world, SystemContext context)
    {
        bool all = _showAll && _frames - _windowDrawnAt <= 2;
        NavigationSettings settings = world.Settings<NavigationSettings>();
        float radius = MathF.Max(settings.AgentType(0).Radius, 0.1f);
        Span<Vector3> arc = stackalloc Vector3[ArcSteps + 1];
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshLink3D> links = chunk.GetReadOnlySpan<NavMeshLink3D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshLink3D link = links[at];
                Matrix4x4 matrix = Navigation3D.Matrix(placed[at]);
                Vector3 start = Vector3.Transform(link.Start, matrix);
                Vector3 end = Vector3.Transform(link.End, matrix);
                Vector4 color = link.Area >= 2 ? ColorOf(settings, link.Area) : LinkColor;
                float lift = MathF.Abs(end.Y - start.Y) > 0.05f ? Math.Clamp(Vector3.Distance(start with { Y = 0f }, end with { Y = 0f }) / 4f, 0.25f, 1.5f) : 0f;
                float height = MathF.Max(start.Y, end.Y) + lift - ((start.Y + end.Y) / 2f);
                for (int step = 0; step <= ArcSteps; step++)
                {
                    float done = step / (float)ArcSteps;
                    arc[step] = Vector3.Lerp(start, end, done) + new Vector3(0f, (lift > 0f ? 4f * height * done * (1f - done) : 0f) + Lift, 0f);
                }

                context.Gizmos.Linestrip(arc, color);
                context.Gizmos.Circle(start + new Vector3(0f, Lift, 0f), Flat, radius, color, 16);
                context.Gizmos.Circle(end + new Vector3(0f, Lift, 0f), Flat, radius, color, 16);

                Vector3 along = (end - start) with { Y = 0f };
                Vector3 way = along.LengthSquared() > 1e-6f ? Vector3.Normalize(along) : Vector3.UnitZ;
                Vector3 across = new(-way.Z, 0f, way.X);
                if (link.Width > 0f)
                {
                    Vector3 half = across * (link.Width / 2f);
                    context.Gizmos.Line(start - half + new Vector3(0f, Lift, 0f), start + half + new Vector3(0f, Lift, 0f), color);
                    context.Gizmos.Line(end - half + new Vector3(0f, Lift, 0f), end + half + new Vector3(0f, Lift, 0f), color);
                }

                if (!link.BothWays)
                {
                    Vector3 tip = arc[ArcSteps];
                    Vector3 back = Vector3.Normalize(arc[ArcSteps - 1] - tip) * (radius * 0.8f);
                    context.Gizmos.Line(tip, tip + back + (across * radius * 0.5f), color);
                    context.Gizmos.Line(tip, tip + back - (across * radius * 0.5f), color);
                }
            }
        }
    }

    /// <summary>Draws each box picked, or every one while the window is open with Show Nav Mesh: its shape where its entity puts it, in its area's color.</summary>
    private void ShowVolumes(World world, SystemContext context)
    {
        bool all = _showAll && _frames - _windowDrawnAt <= 2;
        NavigationSettings settings = world.Settings<NavigationSettings>();
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshModifierVolume3D> boxes = chunk.GetReadOnlySpan<NavMeshModifierVolume3D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (all || context.Selection.IsSelected(entities[at]))
                {
                    NavMeshModifierVolume3D box = boxes[at];
                    Matrix4x4 shape = Matrix4x4.CreateScale(box.Size) * Matrix4x4.CreateTranslation(box.Center) * Navigation3D.Matrix(placed[at]);
                    context.Gizmos.Cube(shape, ColorOf(settings, box.Area));
                }
            }
        }
    }

    /// <summary>A dot in the middle of each face of a box this size about this middle: +X, +Y, +Z, -X, -Y, -Z, each sliding out of its face.</summary>
    private static void Faces(SceneEditHandles handles, Vector3 size, Vector3 middle, Vector4 color)
    {
        Vector3 half = Vector3.Abs(size) / 2f;
        handles.Color = color;
        for (int face = 0; face < 6; face++)
        {
            Vector3 way = Axis(face % 3) * (face < 3 ? 1f : -1f);
            handles.Slide(middle + (way * half[face % 3]), way);
        }
    }

    /// <summary>
    /// A box's size and middle with the face of dot <see cref="SceneEdit.Index"/> where it is dragged
    /// to: the far face staying, or with Alt the middle.
    /// </summary>
    private static (Vector3 Size, Vector3 Middle) Face(Vector3 size, Vector3 middle, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.PointMoved || edit.Index is < 0 or > 5)
        {
            return (size, middle);
        }

        int axis = edit.Index % 3;
        Vector3 was = Vector3.Abs(size);
        float sign = edit.Index < 3 ? 1f : -1f;
        float far = middle[axis] - (sign * was[axis] / 2f);
        (float length, float mid) = edit.Alt
            ? (MathF.Abs(edit.Point[axis] - middle[axis]) * 2f, middle[axis])
            : (MathF.Abs(edit.Point[axis] - far), (edit.Point[axis] + far) / 2f);
        Vector3 grown = was;
        grown[axis] = MathF.Max(length, Least);
        Vector3 placed = middle;
        placed[axis] = mid;
        return (grown, placed);
    }

    private static Vector3 Axis(int axis) => axis switch
    {
        0 => Vector3.UnitX,
        1 => Vector3.UnitY,
        _ => Vector3.UnitZ,
    };
}
