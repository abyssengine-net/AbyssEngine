using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A click in the Scene panel picks what is under the pointer: the ray through it, what it passes
/// through, and which of that a click picks.
/// </summary>
public sealed class ScenePickTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>
    /// Floor; Tree, an instance of a prefab, and under it Trunk and Leaves, and under Leaves Bird, an
    /// instance of another inside it, with Wing; Rack, which is no instance, and under it Crate, an
    /// instance, with Lid, and Shelf, which is none; an entity of the engine's; and Ball.
    /// </summary>
    private static HierarchyViewModel Scene()
    {
        var tree = new HierarchyViewModel();
        tree.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Floor"),
            Snapshots.Carrying(2, "Tree", Instanced),
            Snapshots.Child(3, 2, "Trunk"),
            Snapshots.Child(4, 2, "Leaves"),
            Snapshots.Carrying(11, "Bird", Instanced, parent: 4),
            Snapshots.Child(12, 11, "Wing"),
            Snapshots.Named(5, "Rack"),
            Snapshots.Carrying(6, "Crate", Instanced, parent: 5),
            Snapshots.Child(7, 6, "Lid"),
            Snapshots.Child(10, 5, "Shelf"),
            Snapshots.Engine(8),
            Snapshots.Named(9, "Ball"),
        ]));
        return tree;
    }

    private static EntityViewModel Row(HierarchyViewModel tree, ulong id) =>
        tree.Entities.Single(row => row.Id == id);

    /// <summary>What each click at one spot picks, a click at a time.</summary>
    private static ulong[] Clicks(HierarchyViewModel tree, int times, params ulong[] under)
    {
        var picked = new ulong[times];
        for (int click = 0; click < times; click++)
        {
            tree.PickInScene(under);
            picked[click] = Assert.Single(tree.PickedIds);
        }

        return picked;
    }

    /// <summary>
    /// The ray through the middle of the view goes the way the camera looks, from its near plane, a
    /// tenth of a unit out; one through a corner goes out by Bevy's field of view, a quarter of a
    /// turn from top to bottom, across the view's own width; and the camera turned turns it.
    /// </summary>
    [Fact]
    public void TheRayThroughAPointGoesWhereTheCameraSeesIt()
    {
        Assert.Equal(MathF.PI / 4f, SceneLens.FieldOfView);
        var camera = new FlyCamera();
        Assert.Equal(0.1f, SceneLens.NearOf(camera), 1e-6f);
        camera.Place(new Vector3(1f, 2f, 3f), Quaternion.Identity);
        var size = new Vector2(200f, 100f);

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, size / 2f, size);
        AssertNear(new Vector3(1f, 2f, 2.9f), origin);
        AssertNear(-Vector3.UnitZ, direction);

        float reach = MathF.Tan(MathF.PI / 8f);
        (_, direction) = SceneLens.Ray(camera, Vector2.Zero, size);
        AssertNear(Vector3.Normalize(new Vector3(-2f * reach, reach, -1f)), direction);

        camera.Place(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        (origin, direction) = SceneLens.Ray(camera, size / 2f, size);
        AssertNear(-Vector3.UnitX, direction);
        AssertNear(new Vector3(-0.1f, 0f, 0f), origin);

        // A point in front of the camera is on the ray through where it is drawn.
        camera.Place(Vector3.Zero, Quaternion.Identity);
        var point = new Vector3(1f, 0.5f, -5f);
        var drawn = new Vector2(
            ((point.X / -point.Z / (reach * 2f)) + 1f) / 2f * size.X,
            (1f - (point.Y / -point.Z / reach)) / 2f * size.Y);
        (_, direction) = SceneLens.Ray(camera, drawn, size);
        AssertNear(Vector3.Normalize(point), direction);

        Assert.Throws<ArgumentOutOfRangeException>(() => SceneLens.Ray(camera, Vector2.Zero, new Vector2(0f, 10f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SceneLens.Ray(camera, Vector2.Zero, new Vector2(10f, -1f)));
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-5f, $"expected {expected}, got {actual}");

    /// <summary>
    /// A click picks what is on top and keeps it in view; one on nothing lets go; what the hierarchy
    /// does not hold is passed over, and so is the engine's own while its entities are left out; and
    /// a search that hides what is picked is emptied.
    /// </summary>
    [Fact]
    public void AClickPicksWhatIsOnTopAndOneOnNothingLetsGo()
    {
        HierarchyViewModel tree = Scene();
        var kept = new List<ulong>();
        var centered = new List<ulong>();
        tree.KeepInView += row => kept.Add(row.Id);
        tree.ScrollTo += row => centered.Add(row.Id);

        tree.PickInScene([9, 1]);
        Assert.Equal([9UL], tree.PickedIds);
        Assert.Equal(9UL, tree.SelectedId);
        Assert.Equal([9UL], kept);
        Assert.Empty(centered);

        tree.PickInScene([]);
        Assert.Empty(tree.PickedIds);

        tree.PickInScene([404, 8, 1]);
        Assert.Equal([1UL], tree.PickedIds);

        tree.ShowEngineEntities = true;
        tree.PickInScene([8, 1]);
        Assert.Equal([8UL], tree.PickedIds);

        tree.Search = "Ball";
        tree.PickInScene([1]);
        Assert.Equal([1UL], tree.PickedIds);
        Assert.Equal(string.Empty, tree.Search);
        Assert.Throws<ArgumentNullException>(() => tree.PickInScene(null!));
    }

    /// <summary>Clicks at one spot go down through what is under it, one at a time, and back to the top.</summary>
    [Fact]
    public void ClicksAtOneSpotGoDownThroughWhatIsUnderIt()
    {
        Assert.Equal([9UL, 1UL, 5UL, 9UL, 1UL], Clicks(Scene(), 5, 9, 1, 5));
    }

    /// <summary>
    /// A part of an instance is picked as the instance first, its outermost root when it is one
    /// inside another, and as itself on the next click; then what is below, past the root, and back
    /// to the root. The root's row is opened for the part and kept in view.
    /// </summary>
    [Fact]
    public void AnInstanceIsPickedWholeFirstAndThenThePartHit()
    {
        HierarchyViewModel tree = Scene();
        var kept = new List<ulong>();
        tree.KeepInView += row => kept.Add(row.Id);
        Row(tree, 2).IsExpanded = false;

        Assert.Equal([2UL, 4UL, 1UL, 2UL, 4UL], Clicks(tree, 5, 4, 2, 1));
        Assert.True(Row(tree, 2).IsExpanded);
        Assert.Equal(4UL, kept[1]);

        tree.Deselect();
        Assert.Equal([2UL, 12UL], Clicks(tree, 2, 12));

        // With the instance picked, another part of it on top is picked itself at once.
        tree.PickInScene([4]);
        Assert.Equal([2UL], tree.PickedIds);
        tree.PickInScene([3]);
        Assert.Equal([3UL], tree.PickedIds);
    }

    /// <summary>
    /// A click on a bone picks its joint itself, inside an instance inside another as much as out,
    /// the first time and again, its rows above opened and it kept in view; Shift adds it, or takes
    /// it away when it is what is looked at; Ctrl takes it away when it is picked and adds it
    /// otherwise; and an entity of the engine's, or one the hierarchy does not hold, is not picked.
    /// A click on what is drawn after it starts again from the top.
    /// </summary>
    [Fact]
    public void AClickOnABonePicksItsJointItself()
    {
        HierarchyViewModel tree = Scene();
        var kept = new List<ulong>();
        tree.KeepInView += row => kept.Add(row.Id);
        Row(tree, 2).IsExpanded = false;

        tree.PickJoint(12);
        Assert.Equal([12UL], tree.PickedIds);
        Assert.True(Row(tree, 2).IsExpanded);
        Assert.Contains(tree.Entities, row => row.Id == 12);
        Assert.Equal(12UL, kept[^1]);

        tree.PickJoint(12);
        Assert.Equal([12UL], tree.PickedIds);

        tree.PickJoint(3, add: true);
        Assert.Equal([12UL, 3UL], tree.PickedIds);
        Assert.Equal(3UL, tree.SelectedId);
        tree.PickJoint(12, add: true);
        Assert.Equal([3UL, 12UL], tree.PickedIds);
        tree.PickJoint(12, add: true);
        Assert.Equal([3UL], tree.PickedIds);

        tree.PickJoint(12, toggle: true);
        Assert.Equal([3UL, 12UL], tree.PickedIds);
        tree.PickJoint(3, toggle: true);
        Assert.Equal([12UL], tree.PickedIds);

        tree.PickJoint(8);
        tree.PickJoint(404);
        tree.PickJoint(8, add: true);
        Assert.Equal([12UL], tree.PickedIds);

        tree.PickInScene([4, 1]);
        tree.PickJoint(4);
        tree.PickInScene([4, 1]);
        Assert.Equal([2UL], tree.PickedIds);
    }

    /// <summary>
    /// An instance's root on top is picked as itself, and the next click goes on below it, where
    /// taking it for its own root would pick it again and again; a part of it is picked as it first.
    /// </summary>
    [Fact]
    public void AnInstancesRootOnTopIsPickedAsItself()
    {
        Assert.Equal([6UL, 1UL, 6UL], Clicks(Scene(), 3, 6, 1));

        HierarchyViewModel tree = Scene();
        Assert.Equal([6UL, 7UL], Clicks(tree, 2, 7));
    }

    /// <summary>
    /// What is under the pointer changing starts again from the top: another on top, or another
    /// between the top and what is picked.
    /// </summary>
    [Fact]
    public void WhatIsUnderThePointerChangingStartsAgainFromTheTop()
    {
        HierarchyViewModel tree = Scene();
        Assert.Equal([9UL, 1UL], Clicks(tree, 2, 9, 1, 5));

        // Crate come between Ball and Floor: from the top, and not on to Rack below.
        tree.PickInScene([9, 6, 1, 5]);
        Assert.Equal([9UL], tree.PickedIds);

        tree.PickInScene([9, 6, 1, 5]);
        tree.PickInScene([5, 1]);
        Assert.Equal([5UL], tree.PickedIds);
    }

    /// <summary>What is picked some other way starts the clicks at one spot again from the top.</summary>
    [Fact]
    public void APickMadeElsewhereStartsTheClicksAgain()
    {
        HierarchyViewModel tree = Scene();
        tree.PickInScene([9, 1]);
        tree.Click(Row(tree, 5));

        tree.PickInScene([9, 1]);
        Assert.Equal([9UL], tree.PickedIds);
    }

    /// <summary>
    /// Shift adds what is on top, and looks at it; takes it away where it is what is looked at; adds
    /// an instance's root for a part of it, and the part where what is looked at is of that instance;
    /// and on nothing, changes nothing.
    /// </summary>
    [Fact]
    public void ShiftAddsWhatIsClickedOrTakesAwayWhatIsLookedAt()
    {
        HierarchyViewModel tree = Scene();
        tree.PickInScene([9, 1]);

        tree.PickInScene([1], add: true);
        Assert.Equal([9UL, 1UL], tree.PickedIds);
        Assert.Equal(1UL, tree.SelectedId);

        tree.PickInScene([1], add: true);
        Assert.Equal([9UL], tree.PickedIds);

        tree.PickInScene([], add: true);
        Assert.Equal([9UL], tree.PickedIds);

        tree.PickInScene([9], add: true);
        Assert.Empty(tree.PickedIds);

        tree.PickInScene([1]);
        tree.PickInScene([4], add: true);
        Assert.Equal([1UL, 2UL], tree.PickedIds);

        tree.PickInScene([4], add: true);
        Assert.Equal([1UL, 2UL, 4UL], tree.PickedIds);
        Assert.Equal(4UL, tree.SelectedId);

        // Something picked already, not the one looked at, is looked at again.
        tree.PickInScene([1], add: true);
        Assert.Equal([2UL, 4UL, 1UL], tree.PickedIds);
    }

    /// <summary>
    /// Ctrl takes away what is picked of what is on top and above it, up to its instance's root, or
    /// to the top where it is in none; and where nothing of that is picked, adds it as Shift does; on
    /// nothing, it changes nothing.
    /// </summary>
    [Fact]
    public void CtrlTakesAwayWhatIsPickedOnTheWayUpOrAdds()
    {
        HierarchyViewModel tree = Scene();
        tree.Click(Row(tree, 5));

        tree.PickInScene([10], toggle: true);
        Assert.Empty(tree.PickedIds);

        tree.PickInScene([10], toggle: true);
        Assert.Equal([10UL], tree.PickedIds);

        tree.Click(Row(tree, 5));
        tree.PickInScene([7], toggle: true);
        Assert.Equal([5UL, 6UL], tree.PickedIds);

        tree.PickInScene([7], toggle: true);
        Assert.Equal([5UL], tree.PickedIds);

        tree.PickInScene([], toggle: true);
        Assert.Equal([5UL], tree.PickedIds);

        // Ctrl before Shift: Rack taken away, where Shift, Ball being looked at, would look at Rack.
        tree.PickInScene([9], add: true);
        tree.PickInScene([5], add: true, toggle: true);
        Assert.Equal([9UL], tree.PickedIds);
    }

    /// <summary>
    /// A rectangle picks what is seen in it as a click would pick it: an instance for a part of it,
    /// in the order the hierarchy lists them, and nothing the hierarchy does not hold or leaves out.
    /// Shift adds; Ctrl takes away the instance and the part itself where it was picked. Each time
    /// it is worked out from what was picked at the press, and what was looked at then is looked at
    /// still while it is picked.
    /// </summary>
    [Fact]
    public void ARectanglePicksWhatIsSeenInItAsAClickWould()
    {
        HierarchyViewModel tree = Scene();

        tree.PickInBox([], [9, 3, 8, 99], BoxPick.Alone);
        Assert.Equal([2UL, 9UL], tree.PickedIds);

        tree.PickInBox([2, 9], [1], BoxPick.Add);
        Assert.Equal([2UL, 1UL, 9UL], tree.PickedIds);
        Assert.Equal(9UL, tree.SelectedId);

        // Grown over the floor and shrunk off it again, with Shift: as it was.
        tree.PickInBox([9], [], BoxPick.Add);
        Assert.Equal([9UL], tree.PickedIds);

        tree.PickInBox([9, 1], [9, 1], BoxPick.Alone);
        Assert.Equal([9UL, 1UL], tree.PickedIds);
        Assert.Equal(1UL, tree.SelectedId);

        tree.PickInBox([2, 12, 9], [12], BoxPick.TakeAway);
        Assert.Equal([9UL], tree.PickedIds);

        tree.PickInBox([9], [3], BoxPick.Alone);
        Assert.Equal([2UL], tree.PickedIds);

        tree.ShowEngineEntities = true;
        tree.PickInBox([], [8], BoxPick.Alone);
        Assert.Equal([8UL], tree.PickedIds);
    }

    /// <summary>
    /// Against a world: a rectangle round the whole view picks the two cubes in it and not the one
    /// hidden behind the first; one over the left of it, the first alone; the icons it was given,
    /// though nothing is drawn there; and canceled, what was picked before it.
    /// </summary>
    [Fact]
    public void ARectangleFindsWhatIsSeenInIt()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        ulong ahead = Made(editor);
        ulong aside = Made(editor);
        ulong behind = Made(editor);
        world.WriteTransform(ahead, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 3f, TranslationZ = -5f });
        world.WriteTransform(behind, Transform.Identity with { TranslationZ = -9f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();

        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        var size = new Vector2(200f, 100f);

        editor.SceneActions.PickInBox(Vector2.Zero, size, size, BoxPick.Alone, []);
        editor.Show();
        Assert.Equal([ahead, aside], editor.Hierarchy.PickedIds);

        editor.SceneActions.PickInBox(new Vector2(size.X * 0.6f, 0f), new Vector2(0f, size.Y), size, BoxPick.Alone, [aside]);
        editor.Show();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);

        editor.SceneActions.PickInBox(Vector2.Zero, new Vector2(10f, 10f), size, BoxPick.Add, [ahead], [behind]);
        editor.Show();
        Assert.Equal([behind, ahead], editor.Hierarchy.PickedIds);

        editor.SceneActions.CancelBox([aside]);
        editor.Show();
        Assert.Equal([aside], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A rectangle seeing more than fit in the first answer finds every one of them, each once.
    /// </summary>
    [Fact]
    public void ARectangleSeeingManyFindsThemAll()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        var made = new List<ulong>();
        for (int cube = 0; cube < 260; cube++)
        {
            ulong entity = Made(editor);
            world.WriteTransform(entity, Transform.Identity with
            {
                TranslationX = -14.25f + (1.5f * (cube % 20)),
                TranslationY = -9f + (1.5f * (cube / 20)),
                TranslationZ = -40f,
            });
            made.Add(entity);
        }

        world.RunBevyFrame();

        var lens = new Lens(Vector3.Zero, Quaternion.Identity, MathF.PI / 4f, 0.1f, 400f, 300f);
        Assert.Equal(made.Order(), world.SeenIn(lens, new Vector2(400f, 300f), Vector2.Zero).Order());
        Assert.Empty(world.SeenIn(lens, new Vector2(-50f, -50f), new Vector2(-10f, -10f)));
    }

    /// <summary>
    /// Against a world: a click through the middle of the view picks the cube in front of the camera,
    /// one where the second is drawn picks that one, and one beside both lets go.
    /// </summary>
    [Fact]
    public void AClickFindsWhatIsDrawnUnderIt()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        ulong ahead = Made(editor);
        ulong aside = Made(editor);
        world.WriteTransform(ahead, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 3f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();

        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        var size = new Vector2(200f, 100f);

        editor.SceneActions.PickInScene(size / 2f, size);
        editor.Show();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);

        // Three across and ten ahead: 0.3 of the way to the edge of a view a quarter-turn high and
        // twice as wide.
        float across = 0.3f / (2f * MathF.Tan(MathF.PI / 8f));
        editor.SceneActions.PickInScene(new Vector2((across + 1f) / 2f * size.X, size.Y / 2f), size);
        editor.Show();
        Assert.Equal([aside], editor.Hierarchy.PickedIds);

        editor.SceneActions.PickInScene(new Vector2(5f, 5f), size, add: true);
        editor.Show();
        Assert.Equal([aside], editor.Hierarchy.PickedIds);

        editor.SceneActions.PickInScene(new Vector2(5f, 5f), size);
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A ray through more than fit in the first answer finds every one of them, nearest first; one
    /// going nowhere finds none.
    /// </summary>
    [Fact]
    public void ARayThroughManyFindsThemAllNearestFirst()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        var made = new List<ulong>();
        for (int cube = 0; cube < 40; cube++)
        {
            ulong entity = Made(editor);
            world.WriteTransform(entity, Transform.Identity with { TranslationZ = -2f - (2f * cube) });
            made.Add(entity);
        }

        world.RunBevyFrame();

        RayHit[] hits = world.CastRay(Vector3.Zero, -Vector3.UnitZ);
        Assert.Equal(made, hits.Select(hit => hit.Entity));
        Assert.Equal(1.5f, hits[0].Distance, 4);
        Assert.Equal(new Vector3(0f, 0f, -1.5f), hits[0].Point);
        Assert.Empty(world.CastRay(Vector3.Zero, Vector3.Zero));
    }

    /// <summary>
    /// Against a world: a light's icon under a click is picked before the cube drawn behind it, and
    /// the next click at the spot goes down to the cube; and the engine marks only the light, where
    /// it is.
    /// </summary>
    [Fact]
    public void AnIconUnderAClickIsPickedBeforeWhatIsDrawnBehindIt()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        ulong cube = Made(editor);
        ulong light = Made(editor, NewEntity.PointLight);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(light, Transform.Identity with { TranslationZ = -2f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();

        editor.Scene.Camera.Place(Vector3.Zero, Quaternion.Identity);
        var size = new Vector2(200f, 100f);
        SceneMarker marked = Assert.Single(new WorldOverlay(world).Markers());
        Assert.Equal((light, MarkerKind.PointLight, new Vector3(0f, 0f, -2f)), (marked.Entity, marked.Kind, marked.Position));

        IReadOnlyList<ulong> icons = SceneGizmos.Under([marked], editor.Scene.Camera, size, size / 2f, 26f);
        Assert.Equal([light], icons);

        editor.SceneActions.PickInScene(size / 2f, size, icons: icons);
        editor.Show();
        Assert.Equal([light], editor.Hierarchy.PickedIds);

        editor.SceneActions.PickInScene(size / 2f, size, icons: icons);
        editor.Show();
        Assert.Equal([cube], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// Against a world: a cube picked is outlined round the square it makes, and one under it as what
    /// is under; the buffer the edges come back in grows to hold them and is kept; nothing picked is
    /// no outline; and bits that do not pack an entity are refused.
    /// </summary>
    [Fact]
    public void WhatIsPickedIsOutlinedByTheEngine()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        ulong cube = Made(editor);
        ulong under = Made(editor);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(under, Transform.Identity with { TranslationX = 2f });
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetParent(under, cube);
        world.Apply(commands);
        world.RunBevyFrame();

        var camera = new FlyCamera();
        var size = new Vector2(200f, 200f);
        Lens lens = SceneLens.Of(camera, size);
        var overlay = new WorldOverlay(world);

        // The front face, half a unit each way, four and a half ahead, in a view a quarter-turn high.
        float half = 0.5f / (4.5f * MathF.Tan(MathF.PI / 8f)) * 100f;
        OutlineEdge[] edges = overlay.Outline([cube], lens).ToArray();
        OutlineEdge[] picked = [.. edges.Where(edge => !edge.Child)];

        Assert.InRange(picked.Sum(edge => Vector2.Distance(edge.From, edge.To)), (8f * half) - 2f, (8f * half) + 2f);
        Assert.All(picked, edge =>
        {
            Vector2 middle = ((edge.From + edge.To) / 2f) - new Vector2(100f);
            Assert.InRange(MathF.Max(MathF.Abs(middle.X), MathF.Abs(middle.Y)), half - 1f, half + 1f);
            Assert.True(Vector2.Dot(edge.Outward, middle) > 0f);
        });

        OutlineEdge[] below = [.. edges.Where(edge => edge.Child)];
        Assert.NotEmpty(below);
        Assert.All(below, edge => Assert.True(edge.From.X > 100f + half));

        Assert.Equal(edges.Length, overlay.Outline([cube], lens).Length);

        // Both picked, the one under is outlined as picked; then the first alone, as before.
        Assert.All(overlay.Outline([cube, under], lens).ToArray(), edge => Assert.False(edge.Child));
        Assert.Equal(edges, overlay.Outline([cube], lens).ToArray());
        Assert.Equal(0, overlay.Outline([], lens).Length);
        Assert.Throws<AbyssException>(() => overlay.Outline([0UL], lens).Length);
    }

    /// <summary>A cube made in the hierarchy, named as made, once the capture after it has shown.</summary>
    private static ulong Made(EditorViewModel editor) => Made(editor, NewEntity.Cube);

    /// <summary>An entity of <paramref name="kind"/> made in the hierarchy, named as made, once the capture after it has shown.</summary>
    private static ulong Made(EditorViewModel editor, NewEntity kind)
    {
        Assert.True(editor.Hierarchy.Edits.Create(kind, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        return editor.Hierarchy.SelectedId;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
