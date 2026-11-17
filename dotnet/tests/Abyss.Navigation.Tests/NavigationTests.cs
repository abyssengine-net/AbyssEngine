using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation.Tests;

/// <summary>
/// The package in a world, as the editor and a game have it: a Nav Mesh Surface 3D baked from the meshes
/// it collects — those under it or its whole scene, on its layers — into a file beside its scene, which
/// keeps its identity as it is baked again; the bake loaded as the surface names it and asked for a
/// path around what stands on the floor; let go of as the surface is cleared or goes; an agent type
/// asked of by its place; colliders taken from a physics package where one gives them; and the
/// Navigation window listing the surfaces, with Bake All.
/// </summary>
public sealed partial class NavigationTests : IDisposable
{
    private const float Step = 1f / 60f;

    private readonly string _assets = Path.Combine(Path.GetTempPath(), $"abyss-navigation-{Guid.NewGuid():N}", "assets");
    private readonly World _world;
    private readonly Schedule _schedule;
    private readonly ComponentType<NavMeshSurface3D> _surface;
    private readonly ComponentType<NavMeshAgent3D> _agent;
    private readonly ComponentType<NavMeshObstacle3D> _obstacle;
    private readonly ComponentType<NavMeshLink3D> _link;
    private readonly ComponentType<NavMeshModifier3D> _modifier;
    private readonly ComponentType<NavMeshModifierVolume3D> _volume;
    private readonly ComponentType<NavMeshSurface2D> _surface2D;
    private readonly ComponentType<NavMeshAgent2D> _agent2D;
    private readonly ComponentType<NavMeshObstacle2D> _obstacle2D;
    private readonly ComponentType<NavMeshLink2D> _link2D;
    private readonly SceneId _scene;

    public NavigationTests()
    {
        Directory.CreateDirectory(Path.Combine(_assets, "scenes"));
        _world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _world.SceneLoader.Database = AssetDatabase.Open(_assets);
        NavigationSettings.Register(_world);
        NavigationView.Register(_world);
        _surface = NavMeshSurface3D.Register(_world);
        _agent = NavMeshAgent3D.Register(_world);
        _obstacle = NavMeshObstacle3D.Register(_world);
        _link = NavMeshLink3D.Register(_world);
        _modifier = NavMeshModifier3D.Register(_world);
        _volume = NavMeshModifierVolume3D.Register(_world);
        _surface2D = NavMeshSurface2D.Register(_world);
        _agent2D = NavMeshAgent2D.Register(_world);
        _obstacle2D = NavMeshObstacle2D.Register(_world);
        _link2D = NavMeshLink2D.Register(_world);
        _scene = _world.CreateScene("Level", Path.Combine(_assets, "scenes", "Level.abyscene"));
        _schedule = new Schedule(_world);
        _schedule.AddPlugin(new NavigationPlugin());
    }

    public void Dispose()
    {
        _schedule.Dispose();
        _world.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_assets)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>What the window drew, and its commands to run.</summary>
    private sealed class Drawn : EditorUi
    {
        public List<string> Said { get; } = [];

        public Dictionary<string, Action<World>> Commands { get; } = [];

        public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

        public override bool Number(string label, ref float value) => Done($"number {label}");

        public override bool Number(string label, ref int value) => Done($"number {label}");

        public override bool Toggle(string label, ref bool value) => Done($"toggle {label}");

        public override bool Text(string label, ref string value) => Done($"text {label}");

        public override bool Button(string label) => Done($"button {label}");

        public override void Command(string label, Action<World> run)
        {
            Commands[label] = run;
            Done($"command {label}");
        }

        public override void Heading(string text) => Done($"heading {text}");

        public override void Label(string text) => Done($"label {text}");

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text[..text.IndexOf("##", StringComparison.Ordinal)]} {icon} {pick}");

        public override void Separator() => Done("separator");

        private bool Done(string what)
        {
            Said.Add(what);
            return false;
        }
    }

    /// <summary>A physics package's colliders, as one gives them: a floor under whatever is asked.</summary>
    private sealed class Colliders : IStaticGeometry3D
    {
        public List<ulong> Asked { get; } = [];

        public MeshGeometry StaticGeometry(World world, IReadOnlyCollection<ulong> entities)
        {
            Asked.AddRange(entities);
            return new MeshGeometry([new(-10f, 0f, -10f), new(10f, 0f, -10f), new(10f, 0f, 10f), new(-10f, 0f, 10f)], [0, 2, 1, 0, 3, 2]);
        }
    }

    /// <summary>
    /// A surface baked from the floor it carries and the crate under it is written beside its scene,
    /// in a folder named as the scene, under its name; loaded as it names it, a path from one side of
    /// the crate to the other goes around it, an agent's radius from it. Baked again, it is written in
    /// its place, keeps its identity, and is read again.
    /// </summary>
    [Fact]
    public void ASurfaceIsBakedBesideItsSceneAndAPathGoesAroundWhatStandsOnIt()
    {
        ulong ground = Floor("Ground");
        Crate(ground, Vector3.Zero);
        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D());

        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
        Put(ground, surface);
        Assert.True(File.Exists(Path.Combine(_assets, "scenes", "Level", "Ground.abynav")));
        Assert.Equal("scenes/Level/Ground.abynav", _world.SceneLoader.Database.PathOf(surface.Baked.Id));

        Run();
        Navigation3D navigation = _world.Navigation3D();
        Assert.Equal([(ground, 0)], navigation.Surfaces);
        NavPath3D path = navigation.FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f));
        Assert.True(path.Found);
        Assert.False(path.Partial);
        Assert.True(path.Corners.Count > 2, "it bends around the crate");
        Assert.Contains(path.Corners, corner => MathF.Abs(corner.Z) >= 1.4f);
        Assert.InRange(path.Corners[^1].X, 5.9f, 6.1f);

        int version = navigation.Version;
        NavMeshSurface3D again = surface;
        Assert.True(NavigationEditing.Bake(_world, ground, ref again));
        Assert.Equal(surface.Baked, again.Baked);
        Put(ground, again);
        Run();
        Assert.True(navigation.Version > version, "read again");
        Assert.True(navigation.FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f)).Found);
    }

    /// <summary>
    /// A surface collecting the entities under it bakes nothing where the floor is elsewhere, and its
    /// whole scene where it collects that; a crate on a layer it leaves out is walked through.
    /// </summary>
    [Fact]
    public void ASurfaceCollectsWhatIsUnderItOrItsSceneOnItsLayers()
    {
        ulong ground = Floor("Ground");
        ulong crate = Crate(ground, Vector3.Zero);
        _world.SetLayer(crate, 3);
        ulong apart = Entity("Navigation", Vector3.Zero);
        NavMeshSurface3D under = Surface(apart, new NavMeshSurface3D());
        Assert.False(NavigationEditing.Bake(_world, apart, ref under));
        Assert.True(under.Baked.IsNone);

        NavMeshSurface3D scene = new() { Collect = NavMeshCollect3D.Scene, Layers = ~LayerMask.Of(3) };
        Assert.Equal([crate, ground], NavigationEditing.Collected(_world, apart, scene with { Layers = LayerMask.Everything }).Where(one => one != apart).Order());
        Assert.True(NavigationEditing.Bake(_world, apart, ref scene));
        Put(apart, scene);
        Assert.Equal("scenes/Level/Navigation.abynav", _world.SceneLoader.Database.PathOf(scene.Baked.Id));

        Run();
        NavPath3D path = _world.Navigation3D().FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f));
        Assert.Equal(2, path.Corners.Count);
    }

    /// <summary>A surface cleared, or gone, has its navmesh let go of, and a path asked of none is none.</summary>
    [Fact]
    public void ANavMeshGoesAsItsSurfaceIsClearedOrGoes()
    {
        ulong ground = Floor("Ground");
        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
        Put(ground, surface);
        Run();
        Navigation3D navigation = _world.Navigation3D();
        Assert.True(navigation.ClosestPoint(new Vector3(1f, 0.5f, 1f), out Vector3 closest));
        Assert.InRange(closest.Y, -0.3f, 0.3f);

        NavMeshSurface3D cleared = surface;
        NavigationEditing.Clear(_world, ground, ref cleared);
        Put(ground, cleared);
        Run();
        Assert.Empty(navigation.Surfaces);
        Assert.Same(NavPath3D.None, navigation.FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f)));
        Assert.True(File.Exists(Path.Combine(_assets, "scenes", "Level", "Ground.abynav")), "the file stays");

        Put(ground, surface);
        Run();
        Assert.Single(navigation.Surfaces);
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.RemoveComponents(_world.CreateArchetype([_surface.Id]), ground);
        _world.Apply(commands);
        Run();
        Assert.Empty(navigation.Surfaces);
    }

    /// <summary>
    /// A surface's agent type is offered by name, as Project Settings lists them; a navmesh is asked
    /// of by its agent type's place; and a wider agent keeps farther from the crate.
    /// </summary>
    [Fact]
    public void AnAgentTypeIsOfferedByNameAndAskedOfByItsPlace()
    {
        ref NavigationSettings settings = ref _world.Settings<NavigationSettings>();
        settings.AgentTypes.Add(new NavAgentType3D { Name = new FixedText32("Ogre"), Radius = 1.2f, Height = 3f, StepHeight = 0.5f, MaxSlope = 40f });
        using var editing = new Schedule(_world);
        editing.AddPlugin(new NavigationEditing());
        Assert.Equal(["Humanoid", "Ogre"], NavigationEditing.AgentTypeNames(_world));
        FieldHint agentType = Assert.Single(_world.HintsInEditor(_surface.Id, _world.HintsOf(_surface.Id)), hint => hint.Field == nameof(NavMeshSurface3D.AgentType));
        Assert.Equal(["Humanoid", "Ogre"], agentType.Choices.Select(choice => choice.Name));

        ulong ground = Floor("Ground");
        Crate(ground, Vector3.Zero);
        NavMeshSurface3D ogre = Surface(ground, new NavMeshSurface3D { AgentType = 1 });
        Assert.True(NavigationEditing.Bake(_world, ground, ref ogre));
        Put(ground, ogre);
        Run();

        Navigation3D navigation = _world.Navigation3D();
        Assert.False(navigation.FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f)).Found);
        NavPath3D path = navigation.FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f), agentType: 1);
        Assert.True(path.Found);
        Assert.Contains(path.Corners, corner => MathF.Abs(corner.Z) >= 2.1f);
    }

    /// <summary>
    /// Two surfaces of one name are written to two files; one that names another's file, as a copy
    /// does, is given its own as it is baked, and leaves the other's as it was.
    /// </summary>
    [Fact]
    public void SurfacesOfOneNameAreWrittenToFilesOfTheirOwn()
    {
        ulong first = Floor("Ground");
        NavMeshSurface3D one = Surface(first, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, first, ref one));
        Put(first, one);

        ulong second = Floor("Ground", new Vector3(30f, 0f, 0f));
        NavMeshSurface3D copy = Surface(second, one);
        Assert.True(NavigationEditing.Bake(_world, second, ref copy));
        Put(second, copy);

        Assert.NotEqual(one.Baked, copy.Baked);
        Assert.Equal("scenes/Level/Ground 2.abynav", _world.SceneLoader.Database.PathOf(copy.Baked.Id));
        Run();
        Navigation3D navigation = _world.Navigation3D();
        Assert.True(navigation.ClosestPoint(new Vector3(0f, 0.5f, 0f), out _));
        Assert.True(navigation.ClosestPoint(new Vector3(30f, 0.5f, 0f), out _));
    }

    /// <summary>A surface of a scene never saved, or with nothing under it to walk, is not baked, and names no file.</summary>
    [Fact]
    public void WhatCannotBeBakedIsNot()
    {
        SceneId draft = _world.CreateScene();
        ulong floating = Floor("Ground", Vector3.Zero, draft);
        NavMeshSurface3D surface = Surface(floating, new NavMeshSurface3D());
        Assert.Null(NavigationEditing.PathFor(_world, floating, surface, out string? why));
        Assert.Contains("save the scene first", why);
        Assert.False(NavigationEditing.Bake(_world, floating, ref surface));
        Assert.True(surface.Baked.IsNone);

        ulong wall = Entity("Wall", Vector3.Zero);
        Carrying(wall, Mesh([new(-5f, 0f, 0f), new(5f, 0f, 0f), new(5f, 3f, 0f), new(-5f, 3f, 0f)], [0, 1, 2, 0, 2, 3]));
        NavMeshSurface3D upright = Surface(wall, new NavMeshSurface3D());
        Assert.False(NavigationEditing.Bake(_world, wall, ref upright));
        Assert.False(File.Exists(Path.Combine(_assets, "scenes", "Level", "Wall.abynav")));
    }

    /// <summary>
    /// Colliders are left out where no physics package gives them, and taken from the one that does,
    /// asked of the entities the surface collects.
    /// </summary>
    [Fact]
    public void ColliderAreTakenFromAPhysicsPackage()
    {
        ulong ground = Entity("Ground", Vector3.Zero);
        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D { Geometry = NavMeshGeometry3D.Colliders });
        int[] none = NavigationEditing.Gather(_world, ground, surface, out string? left).Triangles;
        Assert.Empty(none);
        Assert.Contains("no physics package", left);

        var colliders = new Colliders();
        _world.Services.Add<IStaticGeometry3D>(colliders);
        (Vector3[] vertices, int[] triangles, _, _, _) = NavigationEditing.Gather(_world, ground, surface, out left);
        Assert.Null(left);
        Assert.Equal((4, 6), (vertices.Length, triangles.Length));
        Assert.Equal([ground], colliders.Asked);
        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
    }

    /// <summary>
    /// A navmesh's file holds what it was baked for and its navmesh, read back as it was; one of no
    /// navmesh, of a newer version, or cut short is refused.
    /// </summary>
    [Fact]
    public void ANavMeshsFileIsReadBackAndWhatIsNoneRefused()
    {
        byte[] data = NavMesh3D.Bake(
            [new(-5f, 0f, -5f), new(5f, 0f, -5f), new(5f, 0f, 5f), new(-5f, 0f, 5f)],
            [0, 2, 1, 0, 3, 2],
            NavAgentType3D.Humanoid.Bake());
        byte[] file = NavMeshFile.Write(NavAgentType3D.Humanoid, data);
        Assert.Equal("ABYNAV"u8.ToArray(), file[..6]);
        using (NavMesh3D read = NavMeshFile.Read(file))
        {
            Assert.True(read.Polygons > 0);
        }

        Assert.Throws<InvalidDataException>(() => NavMeshFile.Read("NOTNAV\u0001\0"u8));
        byte[] newer = [.. file];
        newer[6] = NavMeshFile.CurrentVersion + 1;
        Assert.Contains("bake it again", Assert.Throws<InvalidDataException>(() => NavMeshFile.Read(newer)).Message);
        Assert.Throws<InvalidDataException>(() => NavMeshFile.Read(file.AsSpan(0, 30)));
    }

    /// <summary>
    /// The Navigation window lists each surface by name with its agent type and how it is baked,
    /// picking it as it is clicked; Bake Selected, there while a surface is picked, bakes that one,
    /// and Bake All the rest.
    /// </summary>
    [Fact]
    public void TheWindowListsTheSurfacesAndBakesThemAll()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new NavigationEditing());
        ulong ground = Floor("Ground");
        Surface(ground, new NavMeshSurface3D());
        ulong yard = Floor("Yard", new Vector3(30f, 0f, 0f));
        Surface(yard, new NavMeshSurface3D());
        RunBoth(editing);

        EditorWindowItem window = Assert.Single(_world.EditorWindows);
        Assert.Equal("Navigation", window.Path);
        byte[] state = MemoryMarshal.AsBytes<NavigationView>([new NavigationView()]).ToArray();
        var ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Equal(
            [
                "fields NavigationView", "heading Surfaces", $"row Ground   Humanoid · not baked Warning {ground}", $"row Yard   Humanoid · not baked Warning {yard}",
                "separator", "command Bake All", "command Clear All",
            ],
            ui.Said);

        _world.Select([yard], new ulong[1]);
        ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Equal(["separator", "command Bake Selected", "command Bake All", "command Clear All"], ui.Said[4..]);
        ui.Commands["Bake Selected"](_world);
        RunBoth(editing);
        ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Equal($"row Ground   Humanoid · not baked Warning {ground}", ui.Said[2]);
        Assert.Matches(@"^row Yard   Humanoid · \d+ polygons Check " + yard + "$", ui.Said[3]);

        ui.Commands["Bake All"](_world);
        RunBoth(editing);
        ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Matches(@"^row Ground   Humanoid · \d+ polygons Check " + ground + "$", ui.Said[2]);
        Assert.True(_world.Navigation3D().FindPath(new Vector3(-6f, 0f, 0f), new Vector3(6f, 0f, 0f)).Found);
    }

    private void Run()
    {
        _schedule.Run(Step);
        _world.RunBevyFrame();
    }

    private void RunBoth(Schedule editing)
    {
        Run();
        editing.Run(Step);
        _world.RunBevyFrame();
    }

    /// <summary>A floor twenty meters across, its mesh carried by an entity of <paramref name="name"/>.</summary>
    private ulong Floor(string name, Vector3 at = default, SceneId? scene = null)
    {
        ulong floor = Entity(name, at, scene: scene);
        return Carrying(floor, Mesh([new(-10f, 0f, -10f), new(10f, 0f, -10f), new(10f, 0f, 10f), new(-10f, 0f, 10f)], [0, 2, 1, 0, 3, 2]));
    }

    /// <summary>A crate two meters across standing on the floor at <paramref name="at"/>, under <paramref name="parent"/>.</summary>
    private ulong Crate(ulong parent, Vector3 at)
    {
        ulong crate = Entity("Crate", at + new Vector3(0f, 1f, 0f), parent);
        Vector3[] corners = [.. Enumerable.Range(0, 8).Select(bits => new Vector3((bits & 1) == 0 ? -1f : 1f, (bits & 2) == 0 ? -1f : 1f, (bits & 4) == 0 ? -1f : 1f))];
        uint[] faces =
        [
            2, 6, 7, 2, 7, 3, // top
            0, 1, 5, 0, 5, 4, // bottom
            0, 2, 3, 0, 3, 1, // -z
            4, 5, 7, 4, 7, 6, // +z
            0, 4, 6, 0, 6, 2, // -x
            1, 3, 7, 1, 7, 5, // +x
        ];
        return Carrying(crate, Mesh(corners, faces));
    }

    private ulong Entity(string name, Vector3 at, ulong parent = 0, SceneId? scene = null)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        placed.TranslationZ = at.Z;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        _world.Apply(commands);

        commands = _world.CreateCommandBuffer();
        commands.MoveToScene(entity, scene ?? _scene);
        if (parent != 0)
        {
            commands.SetParent(entity, parent);
        }

        _world.Apply(commands);
        _world.SetEntityName(entity, name);
        _world.RunBevyFrame();
        return entity;
    }

    private NavMeshSurface3D Surface(ulong entity, NavMeshSurface3D surface)
    {
        _world.AddComponent(entity, _surface.Id);
        Put(entity, surface);
        return surface;
    }

    private void Put(ulong entity, NavMeshSurface3D surface) =>
        _world.WriteComponent(entity, _surface.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<NavMeshSurface3D>(in surface)));

    private MeshId Mesh(Vector3[] corners, uint[] triangles) =>
        _world.CreateMesh(new MeshData { Positions = [.. corners.SelectMany(corner => new[] { corner.X, corner.Y, corner.Z })], Indices = triangles });

    private ulong Carrying(ulong entity, MeshId mesh)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetMesh(entity, mesh, _world.CreateMaterial(MaterialSpec.Default));
        _world.Apply(commands);
        _world.RunBevyFrame();
        return entity;
    }
}
