using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Entity menu's Move to View, Align with View and Align View to Selected: what is picked put
/// where the Scene panel's view is, whatever it is under, and the view taken to what is picked.
/// </summary>
public sealed class ViewAlignmentTests
{
    private const float Near = 1e-4f;

    /// <summary>
    /// Align with View puts a cube under a moved, turned and scaled parent where the view looks from,
    /// turned the way it looks, its own scale kept; one change named for it, which Ctrl+Z puts back.
    /// </summary>
    [Fact]
    public void AlignWithViewPutsWhatIsPickedWhereTheViewLooksFrom()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, ulong cube) = CubeUnderAParent(world);
        var overlay = new WorldOverlay(world);
        FlyCamera camera = editor.Scene.Camera;
        camera.Place(new Vector3(4f, 3f, 5f), Looking(new Vector3(-4f, -3f, -5f)));
        int made = editor.History.Count;

        Assert.True(editor.SceneActions.AlignWithView(overlay));
        world.RunBevyFrame();

        HandlePlacement placed = overlay.Placements([cube])[0];
        Assert.Equal(camera.Position, placed.World.Translation, Close);
        Assert.Equal(camera.Forward, Vector3.Normalize(-placed.World.Z), Close);
        Assert.Equal(Vector3.Transform(Vector3.UnitY, camera.Rotation), Vector3.Normalize(placed.World.Y), Close);
        Assert.Equal(Vector3.One, placed.Scale);
        Assert.Equal(2f, placed.World.X.Length(), 4);

        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo align Cube with view", editor.History.UndoName);
        editor.History.Undo.Execute();
        Transform back = world.ReadTransform(cube)!.Value;
        Assert.Equal((0f, 0f, 0f), (back.TranslationX, back.TranslationY, back.TranslationZ));
        Assert.Equal(1f, back.RotationW, 5);
    }

    /// <summary>
    /// Move to View puts it at the middle of the view, as far in as the point the view turns round,
    /// turned as it was; in the 2D view both keep its depth, and Align with View keeps its turn too.
    /// </summary>
    [Fact]
    public void MoveToViewPutsItAtTheMiddleOfTheView_AndThe2DViewKeepsItsDepth()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, ulong cube) = CubeUnderAParent(world);
        var overlay = new WorldOverlay(world);
        Quaternion tipped = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.5f);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = 0.5f, RotationX = tipped.X, RotationW = tipped.W });
        world.RunBevyFrame();
        FlyCamera camera = editor.Scene.Camera;
        camera.Place(new Vector3(4f, 3f, 5f), Looking(new Vector3(-4f, -3f, -5f)));

        Assert.True(editor.SceneActions.MoveToView(overlay));
        world.RunBevyFrame();
        HandlePlacement placed = overlay.Placements([cube])[0];
        Assert.Equal(camera.Pivot, placed.World.Translation, Close);
        Assert.Equal(tipped, placed.Rotation);
        Assert.Equal("Undo move Cube to view", editor.History.UndoName);

        // The 2D view's middle elsewhere, and deeper than the cube, which Move to View put at it.
        camera.SetTwoD(true, instant: true);
        camera.LookAt(camera.Pivot + new Vector3(1f, 2f, 7f), camera.Rotation, camera.Size, instant: true);
        float depth = placed.World.Translation.Z;
        Assert.NotEqual(depth, camera.Pivot.Z, 2);
        Quaternion turned = placed.Rotation;
        Assert.True(editor.SceneActions.AlignWithView(overlay));
        world.RunBevyFrame();
        placed = overlay.Placements([cube])[0];
        Assert.Equal(camera.Pivot.X, placed.World.Translation.X, 4);
        Assert.Equal(camera.Pivot.Y, placed.World.Translation.Y, 4);
        Assert.Equal(depth, placed.World.Translation.Z, 4);
        Assert.Equal(turned, placed.Rotation);
    }

    /// <summary>
    /// Align View to Selected takes the view, eased, to look from the cube the way it faces, and
    /// remembers nothing; in the 2D view it only moves the view's middle there.
    /// </summary>
    [Fact]
    public void AlignViewToSelectedTakesTheViewToLookFromIt()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, ulong cube) = CubeUnderAParent(world);
        var overlay = new WorldOverlay(world);
        HandlePlacement placed = overlay.Placements([cube])[0];
        FlyCamera camera = editor.Scene.Camera;
        int made = editor.History.Count;

        Assert.True(editor.SceneActions.AlignViewToSelected(overlay));
        camera.Animate(FlyCamera.MoveSeconds * 2f);
        Assert.Equal(placed.World.Translation, camera.Position, Close);
        Assert.Equal(Vector3.Normalize(-placed.World.Z), camera.Forward, Close);
        Assert.Equal(made, editor.History.Count);

        camera.SetTwoD(true, instant: true);
        Quaternion flat = camera.Rotation;
        float depth = camera.Pivot.Z;
        Assert.True(editor.SceneActions.AlignViewToSelected(overlay));
        camera.Animate(FlyCamera.MoveSeconds * 2f);
        Assert.Equal(placed.World.Translation.X, camera.Pivot.X, 4);
        Assert.Equal(placed.World.Translation.Y, camera.Pivot.Y, 4);
        Assert.Equal(depth, camera.Pivot.Z, 4);
        Assert.True(MathF.Abs(Quaternion.Dot(flat, camera.Rotation)) > 1f - Near, "the 2D view keeps its turn");
    }

    /// <summary>With nothing picked each says so, and nothing moves or is remembered.</summary>
    [Fact]
    public void WithNothingPickedNothingIsAligned()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, _) = CubeUnderAParent(world);
        var overlay = new WorldOverlay(world);
        editor.Hierarchy.Deselect();
        int made = editor.History.Count;

        Assert.Equal("Nothing is picked", editor.SceneActions.WhyNotAligned(overlay));
        Assert.Equal("Nothing is picked", editor.SceneActions.WhyNotViewAligned(overlay));
        Assert.False(editor.SceneActions.AlignWithView(overlay));
        Assert.False(editor.SceneActions.MoveToView(overlay));
        Assert.False(editor.SceneActions.AlignViewToSelected(overlay));
        Assert.Equal(made, editor.History.Count);
    }

    private static readonly IEqualityComparer<Vector3> Close =
        EqualityComparer<Vector3>.Create((a, b) => Vector3.Distance(a, b) < Near, _ => 0);

    /// <summary>
    /// A cube, picked, at the origin of a parent moved to (3, 1, -2), turned a quarter about Y and
    /// scaled twice, its world worked out.
    /// </summary>
    private static (EditorViewModel Editor, ulong Cube) CubeUnderAParent(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong parent = editor.Hierarchy.SelectedId;
        Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        world.WriteTransform(parent, Transform.Identity with
        {
            TranslationX = 3f,
            TranslationY = 1f,
            TranslationZ = -2f,
            RotationY = quarter.Y,
            RotationW = quarter.W,
            ScaleX = 2f,
            ScaleY = 2f,
            ScaleZ = 2f,
        });

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Cube, editor.Hierarchy.RowOf(parent)));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong cube = editor.Hierarchy.SelectedId;
        Assert.NotEqual(parent, cube);
        world.RunBevyFrame();
        return (editor, cube);
    }

    /// <summary>Turned to look along <paramref name="forward"/>, upright.</summary>
    private static Quaternion Looking(Vector3 forward)
    {
        forward = Vector3.Normalize(forward);
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            -forward.X, -forward.Y, -forward.Z, 0f,
            0f, 0f, 0f, 1f));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
