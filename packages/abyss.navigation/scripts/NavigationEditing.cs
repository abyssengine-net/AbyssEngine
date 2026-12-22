using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Native;
using Abyss.Navigation;

[assembly: AbyssPlugin<NavigationEditing>]

namespace Abyss.Navigation;

/// <summary>What the Navigation window keeps for whoever edits the game.</summary>
[WindowState]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavigationView
{
    /// <summary>Whether every navmesh is drawn in the Scene while the window is open.</summary>
    [Tooltip("Draws every navmesh in the Scene while this window is open; a picked surface's is drawn either way.")]
    public bool ShowNavMesh = true;

    /// <summary>Whether every agent and obstacle is drawn in the Scene while the window is open.</summary>
    [Tooltip("Draws every agent, with the path it walks, and every obstacle in the Scene while this window is open; a picked one is drawn either way.")]
    public bool ShowAgents;

    /// <summary>Every navmesh drawn, and the agents and obstacles picked.</summary>
    public NavigationView()
    {
    }
}

/// <summary>
/// Navigation in the editor: a <see cref="NavMeshSurface3D"/> baked by Bake in its Inspector menu, or
/// with all the others from Window > Navigation > Navigation, which lists them; its Agent Type chosen by
/// name, as Project Settings > Navigation names them; and its navmesh drawn in the Scene, translucent
/// blue with its edges, while it is selected or the window is open.
/// </summary>
/// <remarks>
/// <para>
/// A bake gathers the triangles the surface is baked from (the meshes and Terrains of the entities it
/// collects, as placed now, the colliders a physics package provides through
/// <see cref="IStaticGeometry3D"/>, or both) on its layers and enabled, and has Recast build its agent
/// type's navmesh from them. The navmesh is written beside the scene, in a folder named after the
/// scene, under the surface's name (<c>scenes/Level1/Ground.abynav</c>), rewritten in place on each
/// bake so it keeps its identity. The surface's reference to it is the undo step; the file stays as
/// written.
/// </para>
/// <para>
/// Clear removes the surface's reference to its bake. The file stays among the assets, and the next
/// bake rewrites it.
/// </para>
/// </remarks>
[EditorOnly]
public sealed partial class NavigationEditing : IPlugin
{
    /// <summary>How far above the floor the navmesh is drawn, in meters, so it shows over what it lies on.</summary>
    internal const float Lift = 0.02f;

    private static readonly Vector4 Fill = new(0.25f, 0.62f, 1f, 0.35f);
    private static readonly Vector4 Outline = new(0.2f, 0.52f, 1f, 1f);
    private static readonly Vector4 Edges = new(0.45f, 0.75f, 1f, 0.45f);
    internal static readonly Vector4 AgentColor = new(0.94f, 0.71f, 0.24f, 1f);
    internal static readonly Vector4 PathColor = new(1f, 0.88f, 0.54f, 1f);
    internal static readonly Vector4 ObstacleColor = new(0.6f, 0.68f, 0.8f, 1f);
    internal static readonly Vector4 CarveColor = new(0.95f, 0.5f, 0.2f, 1f);

    // A gizmo's circle lies across its own Z; turned so, it lies flat on the floor.
    private static readonly Quaternion Flat = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);

    private readonly List<(ulong Entity, NavMeshSurface3D Surface)> _surfaces = [];
    private readonly Dictionary<ulong, int> _drawn = [];
    private readonly Dictionary<ulong, List<string>> _areaDrawings = [];
    private long _frames;
    private long _windowDrawnAt = long.MinValue / 2;
    private bool _showAll;
    private bool _showAgents;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        schedule.ChoicesInEditor<NavMeshSurface3D>(nameof(NavMeshSurface3D.AgentType), AgentTypeNames);
        schedule.ChoicesInEditor<NavMeshAgent3D>(nameof(NavMeshAgent3D.AgentType), AgentTypeNames);
        BuildAreas(schedule);
        schedule.ComponentMenu<NavMeshSurface3D>("Bake", static (World world, ulong entity, ref NavMeshSurface3D surface) => Bake(world, entity, ref surface));
        schedule.ComponentMenu<NavMeshSurface3D>("Clear", Clear);
        Build2D(schedule);
        schedule.EditorWindow<NavigationView>("Navigation", Draw);

        // Alone, as it draws with the world.
        SystemId drawing = schedule.Add("NavMesh drawing", [world.Component<NavMeshSurface3D>().Read()], context => Show(world, context));
        schedule.RunAlone(drawing);

        // Drawn as gizmos, the Scene panel's alone, again each frame as agents walk.
        schedule.Add("NavMesh agent drawing", [world.Component<NavMeshAgent3D>().Read(), world.GlobalTransform().Read()], context => ShowAgents(world, context));
        schedule.Add("NavMesh obstacle drawing", [world.Component<NavMeshObstacle3D>().Read(), world.GlobalTransform().Read()], ShowObstacles);
    }

    /// <summary>The agent types' names, in Project Settings > Navigation's order: what a surface's Agent Type offers.</summary>
    internal static IReadOnlyList<string> AgentTypeNames(World world)
    {
        NavigationSettings settings = world.Settings<NavigationSettings>();
        var names = new string[settings.AgentTypes.Count];
        for (int at = 0; at < names.Length; at++)
        {
            string name = settings.AgentTypes[at].Name.ToString();
            names[at] = name.Length > 0 ? name : $"Agent Type {at + 1}";
        }

        return names;
    }

    /// <summary>Bakes the navmesh of the surface on <paramref name="entity"/>, which names its file after; said in the log where it cannot.</summary>
    /// <returns>Whether it was baked.</returns>
    internal static bool Bake(World world, ulong entity, ref NavMeshSurface3D surface)
    {
        string name = Named(world, entity);
        NavAgentType3D agent = world.Settings<NavigationSettings>().AgentType(surface.AgentType);
        string? path = PathFor(world, entity, surface, out string? why);
        if (path is null)
        {
            Log.Warning($"Navigation: {name} was not baked: {why}");
            return false;
        }

        Gathered gathered = Gather(world, entity, surface, out string? left);
        if (left is not null)
        {
            Log.Warning($"Navigation: {name}: {left}");
        }

        if (gathered.Triangles.Length == 0)
        {
            Log.Warning($"Navigation: {name} was not baked: it collects nothing to walk on, no {What(surface.Geometry)} on its layers.");
            return false;
        }

        byte[] data;
        int polygons;
        int[] triangles = gathered.Triangles;
        try
        {
            data = NavMesh3D.Bake(gathered.Vertices, triangles, gathered.Areas, gathered.Volumes, gathered.Links, agent.Bake());
            using NavMesh3D baked = NavMesh3D.Load(data);
            polygons = baked.Polygons;
        }
        catch (Exception refused) when (refused is InvalidOperationException or ArgumentException or InvalidDataException)
        {
            Log.Warning($"Navigation: {name} was not baked: {refused.Message}");
            return false;
        }

        surface.Baked = world.SaveAssetFile(path, NavMeshFile.Write(agent, data));
        if (world.Services.TryGet(out Navigation3D? navigation))
        {
            navigation.Forget(entity);
        }

        string links = gathered.Links.Length > 0 ? $" and {gathered.Links.Select(link => link.Id).Distinct().Count()} links" : string.Empty;
        Log.Info($"Navigation: {name} baked for {agent.Name}, {polygons} polygons from {triangles.Length / 3} triangles{links}, in {path}.");
        return true;
    }

    /// <summary>Has the surface on <paramref name="entity"/> name no bake.</summary>
    internal static void Clear(World world, ulong entity, ref NavMeshSurface3D surface) => surface.Baked = FileRef.None;

    /// <summary>Bakes every surface of the world's scenes, as Bake All does, or those <paramref name="only"/> says, as Bake Selected does.</summary>
    /// <returns>How many were baked.</returns>
    internal static int BakeAll(World world, Func<ulong, bool>? only = null)
    {
        int baked = 0;
        foreach ((ulong entity, NavMeshSurface3D held) in SurfacesOf(world).Where(surface => only?.Invoke(surface.Entity) ?? true))
        {
            NavMeshSurface3D surface = held;
            if (Bake(world, entity, ref surface))
            {
                Write(world, entity, surface);
                baked++;
            }
        }

        foreach ((ulong entity, NavMeshSurface2D held) in SurfacesOf2D(world).Where(surface => only?.Invoke(surface.Entity) ?? true))
        {
            NavMeshSurface2D surface = held;
            if (Bake2D(world, entity, ref surface))
            {
                Write2D(world, entity, surface);
                baked++;
            }
        }

        return baked;
    }

    /// <summary>Has every surface of the world's scenes name no bake, as Clear All does.</summary>
    internal static void ClearAll(World world)
    {
        foreach ((ulong entity, NavMeshSurface3D held) in SurfacesOf(world))
        {
            NavMeshSurface3D surface = held;
            Clear(world, entity, ref surface);
            Write(world, entity, surface);
        }

        foreach ((ulong entity, NavMeshSurface2D held) in SurfacesOf2D(world))
        {
            NavMeshSurface2D surface = held;
            Clear2D(world, entity, ref surface);
            Write2D(world, entity, surface);
        }
    }

    /// <summary>
    /// What <paramref name="surface"/> on <paramref name="entity"/> is baked from, in world space: the
    /// triangles of what it collects, three corners' indices each, with the area each is of, by the
    /// nearest <see cref="NavMeshModifier3D"/>, those it leaves out left out; the boxes of its
    /// <see cref="NavMeshModifierVolume3D"/>s and the ways across of its <see cref="NavMeshLink3D"/>s.
    /// What is left out for want of a physics package in <paramref name="left"/>.
    /// </summary>
    internal static Gathered Gather(World world, ulong entity, in NavMeshSurface3D surface, out string? left)
    {
        left = null;
        List<ulong> collected = Collected(world, entity, surface);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var areas = new List<byte>();
        ComponentId global = world.GlobalTransform().Id;
        Dictionary<ulong, int> areaOf = [];
        foreach (ulong one in collected)
        {
            if (AreaOf(world, one) is { } area)
            {
                areaOf[one] = area;
            }
        }

        if (surface.Geometry is NavMeshGeometry3D.Meshes or NavMeshGeometry3D.Both)
        {
            ComponentId? terrain = world.ComponentByName("Terrain");
            float cell = world.Settings<NavigationSettings>().AgentType(surface.AgentType).Bake().Cell;
            foreach ((ulong one, int area) in areaOf)
            {
                if (world.MeshCarried(one) is { Value: not 0 } mesh && world.MeshGeometry(mesh) is { } geometry)
                {
                    GlobalTransform placed = Placed(world, one, global);
                    Add(vertices, triangles, areas, area, geometry, point => Apply(placed, point));
                }

                if (terrain is { } carried && world.ComponentsOf(one).Contains(carried) && Ground(world, one) is { } ground)
                {
                    GlobalTransform placed = Placed(world, one, global);
                    Add(vertices, triangles, areas, area, ground.Triangles(Step(ground, placed, cell)), point => Apply(placed, point));
                }
            }
        }

        if (surface.Geometry is NavMeshGeometry3D.Colliders or NavMeshGeometry3D.Both)
        {
            if (world.Services.TryGet(out IStaticGeometry3D? statics))
            {
                // Asked an area at a time, so each collider's triangles are of its entity's.
                foreach (IGrouping<int, ulong> same in areaOf.GroupBy(pair => pair.Value, pair => pair.Key).OrderBy(group => group.Key))
                {
                    Add(vertices, triangles, areas, same.Key, statics.StaticGeometry(world, [.. same]), static point => point);
                }
            }
            else
            {
                left = "its colliders were left out: no physics package gives them. Install Physics 3D, or bake it from meshes.";
            }
        }

        var volumes = new List<NavMeshBakeVolume3D>();
        var links = new List<NavMeshBakeLink3D>();
        uint linked = 0;
        float radius = MathF.Max(world.Settings<NavigationSettings>().AgentType(surface.AgentType).Radius, 0.1f);
        ComponentId volume = world.Component<NavMeshModifierVolume3D>().Id;
        ComponentId link = world.Component<NavMeshLink3D>().Id;
        foreach (ulong one in collected)
        {
            IReadOnlyCollection<ComponentId> carried = world.ComponentsOf(one);
            if (carried.Contains(volume))
            {
                NavMeshModifierVolume3D box = Read<NavMeshModifierVolume3D>(world, one);
                Matrix4x4 matrix = Navigation3D.Matrix(Placed(world, one, global));
                Matrix4x4.Decompose(matrix, out Vector3 scale, out Quaternion rotation, out _);
                volumes.Add(new NavMeshBakeVolume3D(Vector3.Transform(box.Center, matrix), box.Size * Vector3.Abs(scale), rotation, box.Area));
            }

            if (carried.Contains(link))
            {
                NavMeshLink3D across = Read<NavMeshLink3D>(world, one);
                if (across.Area != NavigationSettings.NotWalkable)
                {
                    Matrix4x4 matrix = Navigation3D.Matrix(Placed(world, one, global));
                    uint id = linked++;
                    links.AddRange(Widths(Vector3.Transform(across.Start, matrix), Vector3.Transform(across.End, matrix), across.Width, radius, new Vector3(matrix.M11, 0f, matrix.M13))
                        .Select(ends => new NavMeshBakeLink3D(ends.Start, ends.End, radius, across.Area, across.BothWays, id)));
                }
            }
        }

        return new Gathered([.. vertices], [.. triangles], [.. areas], [.. volumes], [.. links]);
    }

    /// <summary>
    /// The area an entity's meshes and colliders are baked as, by the nearest
    /// <see cref="NavMeshModifier3D"/> - its own, or the nearest above it that applies to its children -
    /// Walkable where none is; null where that one leaves them out.
    /// </summary>
    internal static int? AreaOf(World world, ulong entity)
    {
        ComponentId modifier = world.Component<NavMeshModifier3D>().Id;
        for (ulong? at = entity; at is { } one; at = world.ParentOf(one))
        {
            if (!world.ComponentsOf(one).Contains(modifier))
            {
                continue;
            }

            NavMeshModifier3D changes = Read<NavMeshModifier3D>(world, one);
            if (one != entity && !changes.ApplyToChildren)
            {
                continue;
            }

            return changes.LeaveOut ? null : changes.Area;
        }

        return NavigationSettings.Walkable;
    }

    /// <summary>
    /// A link's ends as links side by side across <paramref name="width"/>, an agent's width apart,
    /// square to the way it goes seen from above, in Recast's space, or along <paramref name="sideways"/>,
    /// its entity's X there, where it goes straight up.
    /// </summary>
    private static IEnumerable<(Vector3 Start, Vector3 End)> Widths(Vector3 start, Vector3 end, float width, float radius, Vector3 sideways)
    {
        int count = Math.Max(1, (int)MathF.Floor(MathF.Max(width, 0f) / (radius * 2f)));
        Vector3 along = (end - start) with { Y = 0f };
        Vector3 across = along.LengthSquared() > 1e-6f
            ? Vector3.Normalize(new Vector3(-along.Z, 0f, along.X))
            : Vector3.Normalize(sideways.LengthSquared() > 1e-6f ? sideways : Vector3.UnitX);
        for (int at = 0; at < count; at++)
        {
            float offset = count == 1 ? 0f : ((at + 0.5f) / count * width) - (width / 2f);
            yield return (start + (across * offset), end + (across * offset));
        }
    }

    /// <summary>What a surface is baked from; see <see cref="Gather"/>.</summary>
    internal sealed record Gathered(Vector3[] Vertices, int[] Triangles, byte[] Areas, NavMeshBakeVolume3D[] Volumes, NavMeshBakeLink3D[] Links);

    /// <summary>
    /// The entities a surface collects: itself and those under it, or every one of its scene; each
    /// active, with what holds it, and on one of its layers.
    /// </summary>
    internal static List<ulong> Collected(World world, ulong entity, in NavMeshSurface3D surface) =>
        Collected(world, entity, surface.Layers, surface.Collect == NavMeshCollect3D.Scene);

    /// <summary>The entities a surface in 3D or 2D collects, on <paramref name="layers"/>: those of its scene where <paramref name="scene"/> says, else itself and those under it.</summary>
    internal static List<ulong> Collected(World world, ulong entity, LayerMask layers, bool scene)
    {
        SceneId of = world.SceneOf(entity);
        IEnumerable<ulong> candidates = of == SceneId.None ? [entity] : world.EntitiesIn(of);
        var collected = new List<ulong>();
        foreach (ulong one in candidates)
        {
            if (layers.Contains(world.LayerOf(one))
                && (scene || IsUnder(world, one, entity))
                && Active(world, one))
            {
                collected.Add(one);
            }
        }

        return collected;
    }

    /// <summary>Where a surface's bake is written, among the assets; null, and why, where it cannot be.</summary>
    internal static string? PathFor(World world, ulong entity, in NavMeshSurface3D surface, out string? why) =>
        PathFor(world, entity, surface.Baked, out why);

    /// <summary>Where the bake of the surface on <paramref name="entity"/>, in 3D or 2D, naming <paramref name="baked"/> now, is written; null, and why, where it cannot be.</summary>
    internal static string? PathFor(World world, ulong entity, FileRef baked, out string? why)
    {
        why = null;
        AssetDatabase assets = world.SceneLoader.Database;
        if (assets.Root.Length == 0)
        {
            why = "no project is open, whose assets its navmesh would be among.";
            return null;
        }

        // The file it names already, where no other surface names it too, so the bake keeps its identity.
        List<(ulong Entity, FileRef Baked)> all = [.. SurfacesOf(world).Select(other => (other.Entity, other.Surface.Baked)), .. SurfacesOf2D(world).Select(other => (other.Entity, other.Surface.Baked))];
        bool Taken(FileRef file) => all.Any(other => other.Entity != entity && other.Baked == file);
        HashSet<string> named = [.. all.Where(other => other.Entity != entity && !other.Baked.IsNone).Select(other => assets.PathOf(other.Baked.Id)).OfType<string>()];
        if (!baked.IsNone && assets.PathOf(baked.Id) is { } kept && kept.EndsWith(NavMeshFile.Extension, StringComparison.OrdinalIgnoreCase) && !Taken(baked))
        {
            return kept;
        }

        string scene = world.ScenePath(world.SceneOf(entity));
        if (scene.Length == 0)
        {
            why = "its scene was never saved, and its navmesh is kept beside it: save the scene first.";
            return null;
        }

        string relative = Path.IsPathRooted(scene) ? Path.GetRelativePath(assets.Root, scene) : scene;
        relative = relative.Replace('\\', '/');
        if (relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            why = "its scene is not among the project's assets, and its navmesh is kept beside it.";
            return null;
        }

        string folder = relative[..^Path.GetExtension(relative).Length];
        string file = FileName(world.EntityName(entity) ?? "Nav Mesh Surface");
        string path = $"{folder}/{file}{NavMeshFile.Extension}";
        for (int count = 2; named.Contains(path); count++)
        {
            path = $"{folder}/{file} {count}{NavMeshFile.Extension}";
        }

        return path;
    }

    /// <summary>Every surface of the world, with its entity, as they are now.</summary>
    internal static List<(ulong Entity, NavMeshSurface3D Surface)> SurfacesOf(World world)
    {
        var found = new List<(ulong, NavMeshSurface3D)>();
        using Query query = world.CreateQuery(world.Component<NavMeshSurface3D>().Read());
        foreach (Chunk chunk in query.Resolve())
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshSurface3D> surfaces = chunk.GetReadOnlySpan<NavMeshSurface3D>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                found.Add((entities[at], surfaces[at]));
            }
        }

        return found;
    }

    /// <summary>The window: whether every navmesh is drawn, the surfaces with how each is baked, Bake Selected while one is picked, Bake All and Clear All.</summary>
    private void Draw(EditorUi ui, World world, ref NavigationView view)
    {
        _windowDrawnAt = _frames;
        ui.Fields(ref view);
        _showAll = view.ShowNavMesh;
        _showAgents = view.ShowAgents;

        ui.Heading("Surfaces");
        if (_surfaces.Count == 0 && _surfaces2D.Count == 0)
        {
            ui.Label("No Nav Mesh Surface 3D or 2D in the scenes open.");
        }

        IReadOnlyList<string> agents = AgentTypeNames(world);
        world.Services.TryGet(out Navigation3D? navigation);
        foreach ((ulong entity, NavMeshSurface3D surface) in _surfaces)
        {
            int polygons = -1;
            navigation?.With(entity, navmesh => polygons = navmesh.Polygons);
            SurfaceRow(ui, Named(world, entity), entity, surface.AgentType, surface.Baked, polygons, agents);
        }

        world.Services.TryGet(out Navigation2D? navigation2D);
        foreach ((ulong entity, NavMeshSurface2D surface) in _surfaces2D)
        {
            int polygons = -1;
            navigation2D?.With(entity, navmesh => polygons = navmesh.Polygons);
            SurfaceRow(ui, Named2D(world, entity), entity, surface.AgentType, surface.Baked, polygons, agents);
        }

        ui.Separator();
        if (_surfaces.Any(surface => world.Selection.IsSelected(surface.Entity)) || _surfaces2D.Any(surface => world.Selection.IsSelected(surface.Entity)))
        {
            ui.Command("Bake Selected", static baking => BakeAll(baking, baking.Selection.IsSelected));
        }

        ui.Command("Bake All", static baking => BakeAll(baking));
        ui.Command("Clear All", ClearAll);
    }

    /// <summary>A surface's row in the window: its name, its agent type, and how it is baked.</summary>
    private static void SurfaceRow(EditorUi ui, string name, ulong entity, int agentType, FileRef baked, int polygons, IReadOnlyList<string> agents)
    {
        string agent = agentType >= 0 && agentType < agents.Count ? agents[agentType] : "Humanoid";
        (string state, EditorIcon icon) = baked.IsNone
            ? ("not baked", EditorIcon.Warning)
            : polygons >= 0 ? ($"{polygons} polygons", EditorIcon.Check) : ("its navmesh could not be read", EditorIcon.Error);
        ui.Row($"{name}   {agent} · {state}##{entity}", icon, entity);
    }

    /// <summary>
    /// Draws each surface's navmesh in the Scene while it is picked, or while the window is open with
    /// Show Nav Mesh on, drawn again as a navmesh is loaded or let go of and taken away otherwise; and
    /// keeps the surfaces for the window.
    /// </summary>
    private void Show(World world, SystemContext context)
    {
        _frames++;
        _surfaces.Clear();
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshSurface3D> surfaces = chunk.GetReadOnlySpan<NavMeshSurface3D>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                _surfaces.Add((entities[at], surfaces[at]));
            }
        }

        // The window draws once a frame while it shows, so one not drawn for two frames is closed.
        bool all = _showAll && _frames - _windowDrawnAt <= 2;
        world.Services.TryGet(out Navigation3D? navigation);
        HashSet<ulong> shown = [];
        foreach ((ulong entity, _) in _surfaces)
        {
            if (navigation is null || !(all || context.Selection.IsSelected(entity)))
            {
                continue;
            }

            shown.Add(entity);
            if (_drawn.TryGetValue(entity, out int version) && version == navigation.Version)
            {
                continue;
            }

            _drawn[entity] = navigation.Version;
            if (!navigation.With(entity, navmesh => DrawNavMesh(world, entity, navmesh, depth: null)))
            {
                Forget(world, entity);
            }
        }

        foreach (ulong gone in _drawn.Keys.Where(entity => !shown.Contains(entity)).ToList())
        {
            _drawn.Remove(gone);
            Forget(world, gone);
        }
    }

    /// <summary>
    /// Draws each agent picked, or every one while the window is open with Show Agents: its size, as
    /// a cylinder on the floor it stands on; and, while the game plays, the path it walks and the
    /// corner it heads for, or, while it is edited, the path it would take to where it is sent.
    /// </summary>
    private void ShowAgents(World world, SystemContext context)
    {
        bool all = _showAgents && _frames - _windowDrawnAt <= 2;
        world.Services.TryGet(out Navigation3D? navigation);
        NavigationSettings settings = world.Settings<NavigationSettings>();
        ComponentId global = world.GlobalTransform().Id;
        Span<Vector3> corners = stackalloc Vector3[NavMesh3D.MaxCorners];
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshAgent3D> agents = chunk.GetReadOnlySpan<NavMeshAgent3D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshAgent3D agent = agents[at];
                NavAgentType3D type = settings.AgentType(agent.AgentType);
                Vector3 feet = placed[at].Translation.AsVector3() - new Vector3(0f, agent.BaseOffset, 0f);
                Cylinder(context.Gizmos, feet, type.Radius, type.Height, AgentColor);
                if (navigation is null)
                {
                    continue;
                }

                // Playing, the path it walks; edited, the one it would take, where it is sent.
                int count = navigation.PathOf(entities[at], corners);
                if (count > 0)
                {
                    corners[0] = feet;
                    context.Gizmos.Circle(corners[Math.Min(1, count - 1)], Flat, type.Radius / 3f, PathColor, 12);
                }
                else if (Goal(world, agent, global) is { } goal)
                {
                    NavPath3D path = navigation.FindPath(feet, goal, agent.AgentType);
                    count = Math.Min(path.Corners.Count, corners.Length);
                    for (int corner = 0; corner < count; corner++)
                    {
                        corners[corner] = path.Corners[corner];
                    }
                }

                if (count > 1)
                {
                    for (int corner = 0; corner < count; corner++)
                    {
                        corners[corner].Y += Lift;
                    }

                    context.Gizmos.Linestrip(corners[..count], PathColor);
                    context.Gizmos.Circle(corners[count - 1], Flat, type.Radius, PathColor, 16);
                }
            }
        }
    }

    /// <summary>
    /// Draws each obstacle picked, or every one while the window is open with Show Agents: its shape
    /// where its entity puts it, orange where it is cut out of the navmesh.
    /// </summary>
    private void ShowObstacles(SystemContext context)
    {
        bool all = _showAgents && _frames - _windowDrawnAt <= 2;
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshObstacle3D> obstacles = chunk.GetReadOnlySpan<NavMeshObstacle3D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshObstacle3D obstacle = obstacles[at];
                Vector4 color = obstacle.Carve ? CarveColor : ObstacleColor;
                Matrix4x4 matrix = Navigation3D.Matrix(placed[at]);
                if (obstacle.Shape == NavMeshObstacleShape3D.Box)
                {
                    context.Gizmos.Cube(Matrix4x4.CreateScale(obstacle.Size) * Matrix4x4.CreateTranslation(obstacle.Center) * matrix, color);
                    continue;
                }

                Vector3 x = placed[at].AxisX.AsVector3();
                Vector3 y = placed[at].AxisY.AsVector3();
                Vector3 z = placed[at].AxisZ.AsVector3();
                float radius = MathF.Abs(obstacle.Radius) * MathF.Max(x.Length(), z.Length());
                float height = MathF.Abs(obstacle.Height) * y.Length();
                Vector3 center = Vector3.Transform(obstacle.Center, matrix);
                Cylinder(context.Gizmos, center - new Vector3(0f, height / 2f, 0f), radius, height, color);
            }
        }
    }

    /// <summary>An upright cylinder from <paramref name="foot"/> up, as two rings and four lines between them.</summary>
    private static void Cylinder(Gizmos gizmos, Vector3 foot, float radius, float height, Vector4 color)
    {
        Vector3 top = foot + new Vector3(0f, height, 0f);
        gizmos.Circle(foot + new Vector3(0f, Lift, 0f), Flat, radius, color, 24);
        gizmos.Circle(top, Flat, radius, color, 24);
        foreach (Vector3 side in (ReadOnlySpan<Vector3>)[Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ])
        {
            gizmos.Line(foot + (side * radius), top + (side * radius), color);
        }
    }

    /// <summary>Where an agent is sent, as its fields say while the game is edited: its target where it names one that is there, else its destination.</summary>
    private static Vector3? Goal(World world, in NavMeshAgent3D agent, ComponentId global)
    {
        if (!agent.Target.IsNone && Navigation3D.GlobalOf(world, agent.Target.Entity, global) is { } target)
        {
            return target.Translation.AsVector3();
        }

        return agent.HasDestination ? agent.Destination : null;
    }

    /// <summary>
    /// A navmesh drawn: Walkable's floor in the navmesh's blue and each other area's in its own color,
    /// see-through, with its outline and the edges between its polygons; in the world a little above
    /// the floor it lies on, or, given a <paramref name="depth"/>, flat on the XY plane over a game's
    /// 2D (<see cref="World.DrawInScene2D"/>).
    /// </summary>
    private void DrawNavMesh(World world, ulong entity, NavMesh3D navmesh, float? depth)
    {
        NavigationSettings settings = world.Settings<NavigationSettings>();
        Vector3[] corners = navmesh.Triangles(out byte[] areas);
        List<string> named = _areaDrawings.TryGetValue(entity, out List<string>? held) ? held : [];
        foreach (string gone in named)
        {
            world.ForgetSceneDrawing(gone);
        }

        named.Clear();
        _areaDrawings[entity] = named;
        foreach (IGrouping<byte, int> area in Enumerable.Range(0, areas.Length).GroupBy(triangle => areas[triangle]).OrderBy(group => group.Key))
        {
            Vector3[] floor = [.. area.SelectMany(triangle => new[] { corners[triangle * 3], corners[(triangle * 3) + 1], corners[(triangle * 3) + 2] })];
            if (area.Key == NavigationSettings.Walkable)
            {
                Draw(world, FillName(entity), floor, Fill, navmesh.Outline(), Outline, depth);
                continue;
            }

            string name = $"{FillName(entity)} area {area.Key}";
            named.Add(name);
            Draw(world, name, floor, ColorOf(settings, area.Key) with { W = Fill.W }, [], Outline, depth);
        }

        if (!areas.Contains((byte)NavigationSettings.Walkable))
        {
            Draw(world, FillName(entity), [], Fill, navmesh.Outline(), Outline, depth);
        }

        Draw(world, EdgesName(entity), [], Fill, navmesh.InnerEdges(), Edges, depth);
    }

    /// <summary>A drawing of a navmesh's points, in Recast's space: lifted off the floor they lie on in the world, or flat on the XY plane at <paramref name="depth"/>.</summary>
    private static void Draw(World world, string name, Vector3[] triangles, Vector4 fill, Vector3[] lines, Vector4 lineColor, float? depth)
    {
        if (depth is { } flat)
        {
            world.DrawInScene2D(name, [.. triangles.Select(Plane2D.FromRecast)], fill, [.. lines.Select(Plane2D.FromRecast)], lineColor, flat);
            return;
        }

        world.DrawInScene(name, Lifted(triangles), fill, Lifted(lines), lineColor);
    }

    private void Forget(World world, ulong entity)
    {
        world.ForgetSceneDrawing(FillName(entity));
        world.ForgetSceneDrawing(EdgesName(entity));
        if (_areaDrawings.Remove(entity, out List<string>? named))
        {
            foreach (string name in named)
            {
                world.ForgetSceneDrawing(name);
            }
        }
    }

    private static string FillName(ulong entity) => $"Navigation {entity}";

    private static string EdgesName(ulong entity) => $"Navigation {entity} edges";

    private static Vector3[] Lifted(Vector3[] points)
    {
        for (int at = 0; at < points.Length; at++)
        {
            points[at].Y += Lift;
        }

        return points;
    }

    private static void Write(World world, ulong entity, in NavMeshSurface3D surface) =>
        world.WriteComponent(entity, world.Component<NavMeshSurface3D>().Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<NavMeshSurface3D>(in surface)));

    private static void Add(List<Vector3> vertices, List<int> triangles, List<byte> areas, int area, MeshGeometry geometry, Func<Vector3, Vector3> place)
    {
        int first = vertices.Count;
        foreach (Vector3 point in geometry.Positions)
        {
            vertices.Add(place(point));
        }

        for (int at = 0; at + 2 < geometry.Indices.Length; at += 3)
        {
            triangles.Add(first + (int)geometry.Indices[at]);
            triangles.Add(first + (int)geometry.Indices[at + 1]);
            triangles.Add(first + (int)geometry.Indices[at + 2]);
            areas.Add((byte)Math.Clamp(area, 0, 63));
        }
    }

    /// <summary>The ground of the Terrain on <paramref name="entity"/>; none where its file cannot be read.</summary>
    private static TerrainGround? Ground(World world, ulong entity)
    {
        try
        {
            return world.Terrains.Ground(entity);
        }
        catch (AbyssException)
        {
            return null;
        }
    }

    /// <summary>
    /// How many of a terrain's samples apart its triangles are baked from: the most, a power of two, that
    /// are no wider apart along X or Z, where <paramref name="placed"/> puts them, than a cell Recast
    /// samples the scene in, as triangles finer than a cell are no more ground to it, only more to read.
    /// </summary>
    internal static int Step(TerrainGround ground, in GlobalTransform placed, float cell)
    {
        float cells = ground.Resolution - 1;
        float apart = MathF.Max(
            ground.Size.X / cells * placed.AxisX.AsVector3().Length(),
            ground.Size.Z / cells * placed.AxisZ.AsVector3().Length());
        int step = 1;
        while (step * 2 < cells && step * 2 * apart <= cell)
        {
            step *= 2;
        }

        return step;
    }

    private static T Read<T>(World world, ulong entity)
        where T : unmanaged
    {
        T held = default;
        world.ReadComponent(entity, world.Component<T>().Id, MemoryMarshal.AsBytes(new Span<T>(ref held)));
        return held;
    }

    private static GlobalTransform Placed(World world, ulong entity, ComponentId global)
    {
        if (!world.ComponentsOf(entity).Contains(global))
        {
            return new GlobalTransform
            {
                AxisX = Vector128.Create(1f, 0f, 0f, 0f),
                AxisY = Vector128.Create(0f, 1f, 0f, 0f),
                AxisZ = Vector128.Create(0f, 0f, 1f, 0f),
            };
        }

        Span<byte> bytes = stackalloc byte[ComponentType<GlobalTransform>.Size];
        world.ReadComponent(entity, global, bytes);
        return MemoryMarshal.Read<GlobalTransform>(bytes);
    }

    private static Vector3 Apply(in GlobalTransform placed, Vector3 point) =>
        (placed.AxisX * point.X + placed.AxisY * point.Y + placed.AxisZ * point.Z + placed.Translation).AsVector3();

    private static bool IsUnder(World world, ulong entity, ulong root)
    {
        for (ulong? at = entity; at is { } one; at = world.ParentOf(one))
        {
            if (one == root)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Active(World world, ulong entity)
    {
        for (ulong? at = entity; at is { } one; at = world.ParentOf(one))
        {
            if (!world.IsActiveSelf(one))
            {
                return false;
            }
        }

        return true;
    }

    private static string Named(World world, ulong entity) => world.EntityName(entity) is { Length: > 0 } name ? name : "a Nav Mesh Surface 3D";

    private static string What(NavMeshGeometry3D geometry) => geometry switch
    {
        NavMeshGeometry3D.Colliders => "collider that stands still",
        NavMeshGeometry3D.Both => "mesh or collider",
        _ => "mesh",
    };

    private static string FileName(string name)
    {
        char[] refused = Path.GetInvalidFileNameChars();
        string file = new([.. name.Select(letter => Array.IndexOf(refused, letter) >= 0 ? '_' : letter)]);
        return file.Trim().Length > 0 ? file.Trim() : "Nav Mesh Surface";
    }
}
