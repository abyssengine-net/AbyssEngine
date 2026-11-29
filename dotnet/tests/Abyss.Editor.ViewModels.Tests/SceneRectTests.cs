using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's Rect tool: the rectangle round what is picked, in the plane it lies in, the
/// part of it the pointer takes, and what a drag of each part does - a resize, a turn, a move, and
/// a pivot moved.
/// </summary>
public sealed class SceneRectTests : IDisposable
{
    private static readonly Vector2 Size = new(400f, 300f);

    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>A camera at <paramref name="eye"/> looking at <paramref name="target"/>, upright.</summary>
    private static FlyCamera Looking(Vector3 eye, Vector3 target)
    {
        Vector3 forward = Vector3.Normalize(target - eye);
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        var turned = new Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            -forward.X, -forward.Y, -forward.Z, 0f,
            0f, 0f, 0f, 1f);

        var camera = new FlyCamera();
        camera.Place(eye, Quaternion.CreateFromRotationMatrix(turned));
        return camera;
    }

    /// <summary>Ten in front of the origin, looking at it along -Z, as a 2D game is seen.</summary>
    private static FlyCamera Front() => Looking(new Vector3(0f, 0f, 10f), Vector3.Zero);

    private static Vector2 Screen(FlyCamera camera, Vector3 point) => SceneLens.ToScreen(camera, point, Size)!.Value;

    /// <summary>A sprite placed as the engine places one, with no parent: its rectangle of <paramref name="size"/>, placed by its <paramref name="anchor"/>.</summary>
    private static HandlePlacement Sprite(
        ulong entity,
        Vector3 position,
        Vector2 size,
        Vector2? anchor = null,
        Quaternion? rotation = null,
        Vector3? scale = null,
        PlacedSprite drawn = PlacedSprite.Sprite)
    {
        Vector2 pivot = anchor ?? Vector2.Zero;
        HandlePlacement placed = Mesh(entity, position, new Vector3(-pivot * size, 0f), new Vector3(size / 2f, 0f), rotation, scale);
        return placed with { Sprite = drawn | PlacedSprite.Sprite, Anchor = pivot, SpriteSize = size };
    }

    /// <summary>Something that draws itself in the box of <paramref name="half"/> about <paramref name="center"/>, in its own space, as a mesh does.</summary>
    private static HandlePlacement Mesh(ulong entity, Vector3 position, Vector3 center, Vector3 half, Quaternion? rotation = null, Vector3? scale = null)
    {
        Quaternion turned = rotation ?? Quaternion.Identity;
        Vector3 scaled = scale ?? Vector3.One;
        var world = new Affine(
            Vector3.Transform(Vector3.UnitX, turned) * scaled.X,
            Vector3.Transform(Vector3.UnitY, turned) * scaled.Y,
            Vector3.Transform(Vector3.UnitZ, turned) * scaled.Z,
            position);

        return new HandlePlacement
        {
            Entity = entity,
            Translation = position,
            Rotation = turned,
            Scale = scaled,
            World = world,
            Parent = Affine.Identity,
            DrawsItself = true,
            OwnCenter = center,
            OwnHalf = half,
        };
    }

    private static RectShape RectOf(FlyCamera camera, PivotMode pivot = PivotMode.Center, Vector2? held = null, params HandlePlacement[] placements) =>
        SceneRect.Of(placements, placements[^1].Entity, pivot, held, camera)!.Value;

    /// <summary>Takes <paramref name="part"/> at a point of the world, on the screen.</summary>
    private static SceneRect.Drag Take(HandlePart part, RectShape rect, FlyCamera camera, Vector3 at, params HandlePlacement[] placements) =>
        SceneRect.Drag.Take(part, rect, placements, Screen(camera, at), camera, Size)!;

    private static RectState To(SceneRect.Drag drag, FlyCamera camera, Vector3 at, bool shift = false, bool alt = false, bool scale = false) =>
        drag.To(Screen(camera, at), camera, Size, shift, alt, scale);

    private static void AssertNear(Vector3 expected, Vector3 actual, float within = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    private static void AssertNear(Vector2 expected, Vector2 actual, float within = 1e-3f) =>
        Assert.True(Vector2.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    /// <summary>Two rotations the same, either sign.</summary>
    private static void AssertSameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(expected, actual)) > 0.9999f, $"expected {expected}, got {actual}");

    /// <summary>
    /// A sprite's rectangle is its own, across its X and Y, wherever the camera is: placed by its
    /// pivot, which is where it is in either pivot mode; and it fades as it turns edge on, showing
    /// nothing and taking nothing edge on.
    /// </summary>
    [Fact]
    public void ASpritesRectangleIsItsOwnAcrossItsXAndY()
    {
        FlyCamera camera = Front();
        HandlePlacement sprite = Sprite(1, new Vector3(1f, 0f, 0f), new Vector2(2f, 1f), anchor: new Vector2(-0.5f, -0.5f));

        RectShape rect = RectOf(camera, PivotMode.Center, null, sprite);
        AssertNear(new Vector3(2f, 0.5f, 0f), rect.Center);
        AssertNear(Vector3.UnitX, rect.U);
        AssertNear(Vector3.UnitY, rect.V);
        AssertNear(new Vector2(1f, 0.5f), rect.Half);
        AssertNear(new Vector3(1f, 0f, 0f), rect.Pivot);
        Assert.Equal(1f, rect.Shown);
        AssertNear(new Vector3(1f, 0f, 0f), rect.At(rect.Corner(0)));
        AssertNear(new Vector3(3f, 1f, 0f), rect.At(rect.Corner(2)));
        AssertNear(new Vector3(3f, 0.5f, 0f), rect.At(rect.Side(1)));
        AssertNear(new Vector2(1f, 0.5f), rect.In(new Vector3(3f, 1f, 7f)));
        AssertNear(Vector3.UnitZ, rect.Normal);
        AssertNear(new Vector3(1f, 0f, 0f), RectOf(camera, PivotMode.Pivot, new Vector2(1f, 1f), sprite).Pivot);

        // Seen from above, a sprite's rectangle still lies across its X and Y, nearly edge on.
        FlyCamera above = Looking(new Vector3(0f, 10f, 1f), Vector3.Zero);
        RectShape seen = RectOf(above, PivotMode.Center, null, sprite);
        AssertNear(Vector3.UnitZ, seen.Normal);
        Assert.InRange(seen.Shown, 0f, 0.99f);

        // Turned about Y: four fifths of the way to edge on, it shows by half; edge on, not at all.
        FlyCamera far = Looking(new Vector3(0f, 0f, 1000f), Vector3.Zero);
        HandlePlacement turned = Sprite(1, Vector3.Zero, new Vector2(2f, 1f), rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Acos(0.175f)));
        Assert.InRange(RectOf(far, PivotMode.Center, null, turned).Shown, 0.45f, 0.55f);

        HandlePlacement edgeOn = Sprite(1, Vector3.Zero, new Vector2(2f, 1f), rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        RectShape hidden = RectOf(camera, PivotMode.Center, null, edgeOn);
        Assert.Equal(0f, hidden.Shown);
        Assert.Equal(HandlePart.None, SceneRect.Pick(hidden, camera, Size, Screen(camera, Vector3.Zero)).Part);
        var strokes = new List<HandleStroke>();
        SceneRect.Draw(hidden, camera, Size, HandlePart.None, 0, strokes);
        Assert.Empty(strokes);
        Assert.Null(SceneRect.Drag.Take(HandlePart.RectInside, hidden, [edgeOn], Screen(camera, Vector3.Zero), camera, Size));
    }

    /// <summary>
    /// Anything else's rectangle lies across the two of its own axes the camera sees most of, and
    /// goes round what each picked draws itself - or round what is under it, or where it is - in
    /// that plane; its pivot is at its middle or where the entity picked last is, or where it was put
    /// by hand within it. What is under something else picked is left out, and nothing of any size
    /// has none.
    /// </summary>
    [Fact]
    public void AnythingElsesRectangleLiesAcrossTheAxesTheCameraSeesMostOf()
    {
        HandlePlacement cube = Mesh(1, Vector3.Zero, Vector3.Zero, new Vector3(0.5f));
        HandlePlacement big = Mesh(2, new Vector3(3f, 0f, 0f), Vector3.Zero, new Vector3(1f));

        RectShape front = RectOf(Front(), PivotMode.Center, null, cube);
        AssertNear(Vector3.UnitZ, front.Normal);
        AssertNear(new Vector2(0.5f), front.Half);

        // From above, the plane is across Z and X.
        RectShape above = RectOf(Looking(new Vector3(0f, 10f, 1f), Vector3.Zero), PivotMode.Center, null, cube);
        AssertNear(Vector3.UnitY, above.Normal);
        AssertNear(Vector3.UnitZ, above.U);
        AssertNear(Vector3.UnitX, above.V);

        // From the side, across Y and Z.
        RectShape side = RectOf(Looking(new Vector3(10f, 0f, 0f), Vector3.Zero), PivotMode.Center, null, cube);
        AssertNear(Vector3.UnitX, side.Normal);

        // Turned, the cube's own axes still decide it.
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6f);
        RectShape turned = RectOf(Front(), PivotMode.Center, null, cube with { World = cube.World with { X = Vector3.Transform(Vector3.UnitX, turn), Y = Vector3.Transform(Vector3.UnitY, turn) } });
        AssertNear(Vector3.Transform(Vector3.UnitX, turn), turned.U);

        // Two together: one rectangle round both, in the plane of the one picked last.
        RectShape both = RectOf(Front(), PivotMode.Center, null, cube, big);
        AssertNear(new Vector3(1.75f, 0f, 0f), both.Center);
        AssertNear(new Vector2(2.25f, 1f), both.Half);
        AssertNear(both.Center, both.Pivot);
        AssertNear(new Vector3(3f, 0f, 0f), RectOf(Front(), PivotMode.Pivot, null, cube, big).Pivot);
        AssertNear(new Vector3(4f, -1f, 0f), RectOf(Front(), PivotMode.Pivot, new Vector2(1f, -1f), cube, big).Pivot);

        // What draws nothing itself counts by what is under it, or where it is.
        HandlePlacement parent = Mesh(3, new Vector3(-2f, 0f, 0f), Vector3.Zero, Vector3.Zero) with
        {
            DrawsItself = false,
            Bounded = true,
            Low = new Vector3(-3f, -2f, 0f),
            High = new Vector3(-1f, 2f, 0f),
        };
        AssertNear(new Vector2(3.5f, 2f), RectOf(Front(), PivotMode.Center, null, parent, big).Half);
        HandlePlacement empty = parent with { Bounded = false };
        AssertNear(new Vector2(3f, 1f), RectOf(Front(), PivotMode.Center, null, empty, big).Half);

        // Something under another picked moves with it, and is left out; nothing of any size has none.
        AssertNear(new Vector2(1f), RectOf(Front(), PivotMode.Center, null, cube with { UnderPicked = true }, big).Half);
        Assert.Null(SceneRect.Of([empty], 3, PivotMode.Center, null, Front()));
        Assert.Null(SceneRect.Of([cube with { UnderPicked = true }], 1, PivotMode.Center, null, Front()));
        Assert.Null(SceneRect.Of([], 1, PivotMode.Center, null, Front()));
    }

    /// <summary>
    /// The pointer takes the pivot before a corner, a corner before a side, a side before just
    /// outside a corner, which turns it, and that before the inside; nothing further out.
    /// </summary>
    [Fact]
    public void ThePivotThenACornerThenASideThenJustOutsideThenTheInsideAreTaken()
    {
        FlyCamera camera = Front();
        RectShape rect = RectOf(camera, PivotMode.Center, null, Sprite(1, Vector3.Zero, new Vector2(4f, 2f)));

        (HandlePart, int) At(Vector2 at) => SceneRect.Pick(rect, camera, Size, at);
        Vector2 middle = Screen(camera, Vector3.Zero);
        Vector2 topRight = Screen(camera, new Vector3(2f, 1f, 0f));
        Vector2 right = Screen(camera, new Vector3(2f, 0f, 0f));

        Assert.Equal(HandlePart.RectPivot, At(middle + new Vector2(5f, 0f)).Item1);
        Assert.Equal((HandlePart.RectTopRight, 2), At(topRight + new Vector2(-4f, 4f)));
        Assert.Equal(HandlePart.RectBottomLeft, At(Screen(camera, new Vector3(-2f, -1f, 0f))).Item1);
        Assert.Equal(HandlePart.RectRight, At(right + new Vector2(4f, 0f)).Item1);
        Assert.Equal(HandlePart.RectTop, At(Screen(camera, new Vector3(1f, 1f, 0f)) + new Vector2(0f, -3f)).Item1);
        Assert.Equal(HandlePart.RectLeft, At(Screen(camera, new Vector3(-2f, 0.5f, 0f))).Item1);
        Assert.Equal(HandlePart.RectBottom, At(Screen(camera, new Vector3(-1f, -1f, 0f))).Item1);
        Assert.Equal((HandlePart.RectTurn, 2), At(topRight + new Vector2(10f, -10f)));
        Assert.Equal((HandlePart.RectTurn, 0), At(Screen(camera, new Vector3(-2f, -1f, 0f)) + new Vector2(-12f, 8f)));
        Assert.Equal(HandlePart.None, At(topRight + new Vector2(20f, -20f)).Item1);
        Assert.Equal(HandlePart.RectInside, At(middle + new Vector2(20f, 10f)).Item1);
        Assert.Equal(HandlePart.RectInside, At(topRight + new Vector2(-12f, 12f)).Item1);
        Assert.Equal(HandlePart.None, At(right + new Vector2(30f, 0f)).Item1);

        // So small on the screen that the pivot covers its corners, the pivot is what is taken.
        RectShape tiny = RectOf(camera, PivotMode.Center, null, Sprite(1, Vector3.Zero, new Vector2(0.1f, 0.1f)));
        Assert.Equal(HandlePart.RectPivot, SceneRect.Pick(tiny, camera, Size, Screen(camera, new Vector3(0.05f, 0.05f, 0f))).Part);
    }

    /// <summary>
    /// A corner dragged resizes from the opposite corner, which stays; with Shift along its diagonal,
    /// keeping its proportions; with Alt about the pivot. A side resizes one way only, and never past
    /// nothing. Anything but a sprite is stretched by its scale, along its own axes as they lie in
    /// the rectangle.
    /// </summary>
    [Fact]
    public void ACornerResizesFromTheOppositeOne()
    {
        FlyCamera camera = Front();
        HandlePlacement sprite = Mesh(1, Vector3.Zero, Vector3.Zero, new Vector3(1f, 1f, 0f));
        RectShape rect = RectOf(camera, PivotMode.Center, null, sprite);

        SceneRect.Drag drag = Take(HandlePart.RectTopRight, rect, camera, new Vector3(1f, 1f, 0f), sprite);
        Assert.True(drag.Moving);
        RectState done = To(drag, camera, new Vector3(2f, 2f, 0f));
        Placed placed = Assert.Single(done.Placed);
        AssertNear(new Vector3(0.5f, 0.5f, 0f), placed.Translation);
        AssertNear(new Vector3(1.5f, 1.5f, 1f), placed.Scale);
        Assert.Empty(done.Sprites);
        Assert.False(done.Sized);
        AssertNear(new Vector3(0.5f, 0.5f, 0f), drag.Now.Center);
        AssertNear(new Vector2(1.5f), drag.Now.Half);

        AssertNear(new Vector3(1.5f, 1.25f, 1f), To(drag, camera, new Vector3(2f, 1.5f, 0f)).Placed[0].Scale);
        AssertNear(new Vector3(1.375f, 1.375f, 1f), To(drag, camera, new Vector3(2f, 1.5f, 0f), shift: true).Placed[0].Scale);

        // About the pivot, which stays where it is.
        RectState about = To(drag, camera, new Vector3(2f, 1.5f, 0f), alt: true);
        AssertNear(Vector3.Zero, about.Placed[0].Translation);
        AssertNear(new Vector3(2f, 1.5f, 1f), about.Placed[0].Scale);

        // Back where it began, nothing has changed.
        Assert.True(To(drag, camera, new Vector3(1f, 1f, 0f)).Same(drag.Before));

        // A side one way only, however the pointer goes, and never through the other side.
        SceneRect.Drag widen = Take(HandlePart.RectRight, rect, camera, new Vector3(1f, 0f, 0f), sprite);
        RectState wider = To(widen, camera, new Vector3(2f, 0.7f, 0f));
        AssertNear(new Vector3(0.5f, 0f, 0f), wider.Placed[0].Translation);
        AssertNear(new Vector3(1.5f, 1f, 1f), wider.Placed[0].Scale);
        AssertNear(new Vector3(1.5f, 1.5f, 1f), To(widen, camera, new Vector3(2f, 0f, 0f), shift: true).Placed[0].Scale);
        AssertNear(new Vector3(SceneRect.LeastScale, 1f, 1f), To(widen, camera, new Vector3(-3f, 0f, 0f)).Placed[0].Scale);

        SceneRect.Drag lower = Take(HandlePart.RectBottom, rect, camera, new Vector3(0f, -1f, 0f), sprite);
        AssertNear(new Vector3(1f, 1.5f, 1f), To(lower, camera, new Vector3(0.6f, -2f, 0f)).Placed[0].Scale);

        // Turned a quarter about Z, the rectangle's width is the sprite's own: its own X stretches.
        Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        HandlePlacement upright = Mesh(1, Vector3.Zero, Vector3.Zero, new Vector3(1f, 1f, 0f), quarter);
        RectShape turned = RectOf(camera, PivotMode.Center, null, upright);
        Vector3 rightSide = turned.At(turned.Side(1));
        RectState stretched = To(Take(HandlePart.RectRight, turned, camera, rightSide, upright), camera, rightSide + turned.U);
        AssertNear(new Vector3(1.5f, 1f, 1f), stretched.Placed[0].Scale);
        AssertSameTurn(quarter, stretched.Placed[0].Rotation);

        // Something with depth keeps it.
        HandlePlacement cube = Mesh(2, Vector3.Zero, Vector3.Zero, new Vector3(1f));
        RectShape box = RectOf(camera, PivotMode.Center, null, cube);
        AssertNear(new Vector3(1.5f, 1.5f, 1f), To(Take(HandlePart.RectTopRight, box, camera, new Vector3(1f, 1f, 0f), cube), camera, new Vector3(2f, 2f, 0f)).Placed[0].Scale);
    }

    /// <summary>
    /// A sprite is resized by its size whatever it is drawn as - Simple, Sliced, Tiled or Scaled - from
    /// the size it is drawn at, its scale left as it is; several together each go where their part of
    /// the rectangle goes; and with Space held, each is scaled instead.
    /// </summary>
    [Fact]
    public void ASpriteIsResizedByItsSizeWhateverItIsDrawnAs()
    {
        FlyCamera camera = Front();
        HandlePlacement sliced = Sprite(1, Vector3.Zero, new Vector2(2f, 2f), drawn: PlacedSprite.SizedDraw);
        HandlePlacement simple = Sprite(2, new Vector3(3f, 0f, 2f), new Vector2(2f, 2f));
        RectShape rect = RectOf(camera, PivotMode.Center, null, sliced, simple);
        AssertNear(new Vector2(2.5f, 1f), rect.Half);
        AssertNear(rect.Center, rect.Pivot);

        // The right side, at four, dragged to six in the plane of the one picked last: from minus one,
        // five wide becomes seven, and each keeps its depth.
        SceneRect.Drag drag = Take(HandlePart.RectRight, rect, camera, new Vector3(4f, 0f, 2f), sliced, simple);
        Assert.Equal([new RectSprite(1, null, Vector2.Zero), new RectSprite(2, null, Vector2.Zero)], drag.Before.Sprites);
        Assert.True(drag.Before.Sized);

        RectState done = To(drag, camera, new Vector3(6f, 0f, 2f));
        float by = 7f / 5f;
        AssertNear(new Vector3(-1f + by, 0f, 0f), done.Placed[0].Translation);
        AssertNear(Vector3.One, done.Placed[0].Scale);
        AssertNear(new Vector3(-1f + (4f * by), 0f, 2f), done.Placed[1].Translation);
        AssertNear(Vector3.One, done.Placed[1].Scale);
        Assert.Equal([1ul, 2ul], done.Sprites.Select(sprite => sprite.Entity));
        AssertNear(new Vector2(2f * by, 2f), done.Sprites[0].Size!.Value);
        AssertNear(new Vector2(2f * by, 2f), done.Sprites[1].Size!.Value);

        // With Space, scaled instead, as anything else is, each sprite's size left as the drag found
        // it; let go of, sized again.
        RectState scaled = To(drag, camera, new Vector3(6f, 0f, 2f), scale: true);
        AssertNear(new Vector3(by, 1f, 1f), scaled.Placed[0].Scale);
        AssertNear(new Vector3(by, 1f, 1f), scaled.Placed[1].Scale);
        Assert.Equal(drag.Before.Sprites, scaled.Sprites);
        AssertNear(Vector3.One, To(drag, camera, new Vector3(6f, 0f, 2f)).Placed[1].Scale);

        // A size it is given is where it grows from.
        HandlePlacement given = sliced with { Sprite = PlacedSprite.Sprite | PlacedSprite.SizedDraw | PlacedSprite.SizeGiven };
        SceneRect.Drag again = Take(HandlePart.RectTopRight, RectOf(camera, PivotMode.Center, null, given), camera, new Vector3(1f, 1f, 0f), given);
        Assert.Equal(new Vector2(2f), again.Before.Sprites[0].Size);
        AssertNear(new Vector2(3f), To(again, camera, new Vector3(2f, 2f, 0f)).Sprites[0].Size!.Value);
    }

    /// <summary>
    /// Just outside a corner turns what is picked about the pivot in the rectangle's plane, each
    /// about it and turned with it; Shift in steps of fifteen degrees.
    /// </summary>
    [Fact]
    public void JustOutsideACornerTurnsAboutThePivot()
    {
        FlyCamera camera = Front();
        HandlePlacement first = Sprite(1, new Vector3(3f, 0f, 0f), new Vector2(2f, 2f));
        HandlePlacement last = Sprite(2, Vector3.Zero, new Vector2(2f, 2f));
        RectShape rect = RectOf(camera, PivotMode.Pivot, null, first, last);
        AssertNear(Vector3.Zero, rect.Pivot);

        SceneRect.Drag drag = Take(HandlePart.RectTurn, rect, camera, new Vector3(4.2f, 0f, 0f), first, last);
        RectState done = To(drag, camera, new Vector3(0f, 4.2f, 0f));
        Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        AssertNear(new Vector3(0f, 3f, 0f), done.Placed[0].Translation);
        AssertSameTurn(quarter, done.Placed[0].Rotation);
        AssertNear(Vector3.Zero, done.Placed[1].Translation);
        AssertSameTurn(quarter, done.Placed[1].Rotation);
        AssertNear(Vector3.UnitY, drag.Now.U);

        Vector3 fifty = new(MathF.Cos(50f * MathF.PI / 180f), MathF.Sin(50f * MathF.PI / 180f), 0f);
        AssertSameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f), To(drag, camera, fifty * 4f, shift: true).Placed[1].Rotation);
        AssertSameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 50f * MathF.PI / 180f), To(drag, camera, fifty * 4f).Placed[1].Rotation);

        // Under a parent turned a quarter about Y, one along X: turned in the world as the pointer
        // goes, and written from its parent.
        Quaternion parentTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var parent = new Affine(
            Vector3.Transform(Vector3.UnitX, parentTurn),
            Vector3.Transform(Vector3.UnitY, parentTurn),
            Vector3.Transform(Vector3.UnitZ, parentTurn),
            Vector3.UnitX);
        HandlePlacement child = Mesh(3, Vector3.UnitX, Vector3.Zero, new Vector3(0.5f)) with
        {
            Parent = parent,
            World = parent with { Translation = parent.Point(Vector3.UnitX) },
        };
        RectShape round = RectOf(camera, PivotMode.Center, null, child);
        AssertNear(new Vector3(1f, 0f, -1f), round.Pivot);
        RectState turned = To(Take(HandlePart.RectTurn, round, camera, new Vector3(2.2f, 0f, -1f), child), camera, new Vector3(1f, 1.2f, -1f));
        AssertNear(Vector3.UnitX, turned.Placed[0].Translation);
        AssertSameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f) * parentTurn, parentTurn * turned.Placed[0].Rotation);
    }

    /// <summary>
    /// Snapped, the inside lands what is picked on the move step along the rectangle's sides, its
    /// depth kept, and with Shift along the side it keeps to alone; just outside the rectangle, its
    /// turn about the rectangle's normal lands on the rotate step, Shift's fifteen degrees or not.
    /// </summary>
    [Fact]
    public void SnappedTheRectLandsAMoveAndATurnOnTheSteps()
    {
        FlyCamera camera = Front();
        var steps = new SnapSteps(0.5f, 30f, 0.1f);
        HandlePlacement sprite = Sprite(1, new Vector3(0.1f, 0.2f, 0.3f), new Vector2(4f, 4f));
        RectShape rect = RectOf(camera, PivotMode.Center, null, sprite);
        Vector2 pressed = Screen(camera, new Vector3(1f, 1f, 0.3f));
        SceneRect.Drag drag = SceneRect.Drag.Take(HandlePart.RectInside, rect, [sprite], pressed, camera, Size)!;
        RectState At(Vector2 by, bool shift = false) => drag.To(pressed + by, camera, Size, shift, false, snap: steps);

        At(new Vector2(4f, 0f));
        Vector3 moved = At(new Vector2(31f, -17f)).Placed[0].Translation;
        Assert.Equal(SnapSteps.Land(moved.X, 0.5f), moved.X);
        Assert.Equal(SnapSteps.Land(moved.Y, 0.5f), moved.Y);
        Assert.True(moved.X >= 0.5f, $"{moved}");
        Assert.Equal(0.3f, moved.Z, 5);

        Vector3 kept = At(new Vector2(31f, 9f), shift: true).Placed[0].Translation;
        Assert.Equal(SnapSteps.Land(kept.X, 0.5f), kept.X);
        Assert.Equal(0.2f, kept.Y);

        // Under a parent off the origin, exactly the step's multiples all the way, as the Inspector has them.
        var parent = new Affine(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0.37f, -0.61f, 0f));
        HandlePlacement child = Sprite(3, new Vector3(0.13f, 0.29f, 0.3f), new Vector2(2f, 2f)) with { Parent = parent };
        child = child with { World = child.World with { Translation = parent.Point(child.Translation) } };
        RectShape under = RectOf(camera, PivotMode.Center, null, child);
        Vector2 inside = Screen(camera, parent.Point(child.Translation));
        SceneRect.Drag carried = SceneRect.Drag.Take(HandlePart.RectInside, under, [child], inside, camera, Size)!;
        carried.To(inside + new Vector2(4f, 0f), camera, Size, false, false, snap: steps);
        for (int pixels = 0; pixels <= 90; pixels += 3)
        {
            Vector3 there = carried.To(inside + new Vector2(pixels, -pixels * 0.7f), camera, Size, false, false, snap: new SnapSteps(0.1f, 15f, 0.1f)).Placed[0].Translation;
            Assert.Equal(SnapSteps.Land(there.X, 0.1f), there.X);
            Assert.Equal(SnapSteps.Land(there.Y, 0.1f), there.Y);
        }

        Quaternion seven = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 7f * MathF.PI / 180f);
        HandlePlacement turned = Sprite(2, Vector3.Zero, new Vector2(2f, 2f), rotation: seven);
        RectShape round = RectOf(camera, PivotMode.Pivot, null, turned);
        Vector3 Out(float degrees) => Vector3.Transform(new Vector3(1.2f, 0f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (7f + degrees) * MathF.PI / 180f));
        SceneRect.Drag turn = Take(HandlePart.RectTurn, round, camera, Out(0f), turned);
        double Angle(float degrees, bool shift = false)
        {
            Quaternion q = turn.To(Screen(camera, Out(degrees)), camera, Size, shift, false, snap: steps).Placed[0].Rotation;
            return EulerAngles.FromQuaternion(q.X, q.Y, q.Z, q.W).Z;
        }

        Assert.Equal(60d, Angle(50f), 3);
        Assert.Equal(90d, Angle(90f), 3);
        Assert.Equal(60d, Angle(50f, shift: true), 3);
        Assert.Equal(0d, Angle(3f), 3);
    }

    /// <summary>
    /// The inside moves what is picked in the rectangle's plane, once the pointer has gone three
    /// pixels, from where it was then, so nothing jumps; with Shift along one of its sides only.
    /// </summary>
    [Fact]
    public void TheInsideMovesOnceThePointerHasGoneThreePixels()
    {
        FlyCamera camera = Front();
        HandlePlacement sprite = Sprite(1, Vector3.Zero, new Vector2(4f, 4f));
        RectShape rect = RectOf(camera, PivotMode.Center, null, sprite);
        Vector2 pressed = Screen(camera, new Vector3(1f, 1f, 0f));
        SceneRect.Drag drag = SceneRect.Drag.Take(HandlePart.RectInside, rect, [sprite], pressed, camera, Size)!;
        Assert.False(drag.Moving);

        RectState At(Vector2 by, bool shift = false) => drag.To(pressed + by, camera, Size, shift, false);

        Assert.Same(drag.Before, At(new Vector2(2f, -2f)));
        Assert.False(drag.Moving);
        Assert.True(At(new Vector2(4f, 0f)).Same(drag.Before));
        Assert.True(drag.Moving);

        Vector3 moved = At(new Vector2(24f, 0f)).Placed[0].Translation;
        AssertNear(new Vector2(20f, 0f) + Screen(camera, Vector3.Zero), Screen(camera, moved), 0.01f);
        Assert.Equal(0f, moved.Z);

        moved = At(new Vector2(24f, 9f), shift: true).Placed[0].Translation;
        Assert.Equal(0f, moved.Y);
        Assert.True(moved.X > 0f);
        Assert.Equal(0f, At(new Vector2(24f, 40f), shift: true).Placed[0].Translation.Y);
        Assert.True(At(new Vector2(24f, 40f)).Placed[0].Translation.Y < 0f, "let go of Shift, it goes both ways");
        Assert.Equal(0f, At(new Vector2(4f, 40f), shift: true).Placed[0].Translation.X);
    }

    /// <summary>
    /// One sprite's pivot dragged moves its Anchor and its position under the pointer, the image
    /// staying where it is; near one of the nine named places, it keeps to it.
    /// </summary>
    [Fact]
    public void ASpritesPivotMovesItsAnchorAndTheImageStays()
    {
        FlyCamera camera = Front();
        HandlePlacement sprite = Sprite(1, new Vector3(1f, 0f, 0f), new Vector2(2f, 2f));
        RectShape rect = RectOf(camera, PivotMode.Center, null, sprite);

        SceneRect.Drag drag = Take(HandlePart.RectPivot, rect, camera, new Vector3(1f, 0f, 0f), sprite);
        Assert.True(drag.Before.Pivoted);
        Assert.Equal([new RectSprite(1, null, Vector2.Zero)], drag.Before.Sprites);

        RectState done = To(drag, camera, new Vector3(1.5f, 0.25f, 0f));
        AssertNear(new Vector3(1.5f, 0.25f, 0f), done.Placed[0].Translation);
        AssertNear(Vector3.One, done.Placed[0].Scale);
        AssertNear(new Vector2(0.25f, 0.125f), done.Sprites[0].Anchor);
        Assert.Null(done.Sprites[0].Size);
        AssertNear(new Vector3(1.5f, 0.25f, 0f), drag.Now.Pivot);

        // The image stays: where it is drawn from its new pivot is where it was.
        Vector3 middle = done.Placed[0].Translation + new Vector3(-done.Sprites[0].Anchor * new Vector2(2f), 0f);
        AssertNear(new Vector3(1f, 0f, 0f), middle);

        RectState corner = To(drag, camera, new Vector3(0.05f, 0.95f, 0f));
        Assert.Equal(new Vector2(-0.5f, 0.5f), corner.Sprites[0].Anchor);
        AssertNear(new Vector3(0f, 1f, 0f), corner.Placed[0].Translation);

        // From a pivot at its bottom left corner, the new one is from there.
        HandlePlacement cornered = Sprite(1, new Vector3(1f, 0f, 0f), new Vector2(2f, 2f), anchor: new Vector2(-0.5f, -0.5f));
        RectState from = To(Take(HandlePart.RectPivot, RectOf(camera, PivotMode.Center, null, cornered), camera, new Vector3(1f, 0f, 0f), cornered), camera, new Vector3(2.5f, 0.5f, 0f));
        AssertNear(new Vector2(0.25f, -0.25f), from.Sprites[0].Anchor);
        AssertNear(new Vector3(2.5f, 0.5f, 0f), from.Placed[0].Translation);

        // A sprite drawing a slice is placed by the slice's pivot: its circle moves where the tool
        // works about, as anything else's does, and leaves its Anchor alone.
        HandlePlacement sliced = Sprite(1, Vector3.Zero, new Vector2(2f, 2f), drawn: PlacedSprite.Slice);
        RectShape around = RectOf(camera, PivotMode.Center, null, sliced);
        SceneRect.Drag moving = Take(HandlePart.RectPivot, around, camera, Vector3.Zero, sliced);
        Assert.False(moving.Before.Pivoted);
        Assert.Empty(moving.Before.Sprites);
        Assert.True(To(moving, camera, new Vector3(0.5f, 0.5f, 0f)).Same(moving.Before));
        Assert.NotNull(moving.MovedPivot);

        // Scaled twice as big, its pivot is still a part of its image.
        HandlePlacement scaled = Sprite(1, Vector3.Zero, new Vector2(2f, 2f), scale: new Vector3(2f, 2f, 1f));
        RectState half = To(Take(HandlePart.RectPivot, RectOf(camera, PivotMode.Center, null, scaled), camera, Vector3.Zero, scaled), camera, new Vector3(1f, 0.5f, 0f));
        AssertNear(new Vector2(0.25f, 0.125f), half.Sprites[0].Anchor);
    }

    /// <summary>
    /// The pivot of anything other than one sprite moves where the tool turns and resizes about,
    /// changing nothing; it is kept where it was put within the rectangle as what is picked moves,
    /// left where it was by Escape, and forgotten once something else is picked or the pivot mode
    /// changes.
    /// </summary>
    [Fact]
    public void AnythingElsesPivotIsKeptWithinItsRectangle()
    {
        FlyCamera camera = Front();
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Rect);
        Assert.Equal(SceneTool.Rect, handles.Tool);

        HandlePlacement cube = Mesh(1, Vector3.Zero, Vector3.Zero, new Vector3(1f));
        HandlePlacement other = Mesh(2, new Vector3(4f, 0f, 0f), Vector3.Zero, new Vector3(1f));
        HandlePlacement[] both = [cube, other];
        HandleFrame frame = handles.Frame(both, 2)!.Value;
        AssertNear(new Vector3(2f, 0f, 0f), handles.Rect(camera)!.Value.Pivot);

        Assert.Equal(HandlePart.RectPivot, handles.Point(frame, camera, Size, Screen(camera, new Vector3(2f, 0f, 0f)), false));
        Assert.True(handles.Begin(HandlePart.RectPivot, Screen(camera, new Vector3(2f, 0f, 0f)), frame, both, camera, Size, false));
        Assert.True(handles.Dragging);
        Assert.Equal(HandlePart.RectPivot, handles.Held);
        Assert.Equal("move the pivot of", handles.RectDone);
        RectState done = handles.DragRectTo(Screen(camera, new Vector3(4f, 0.5f, 0f)), camera, Size, false, false);
        Assert.True(done.Same(handles.RectBefore));
        Assert.False(done.Pivoted);
        AssertNear(new Vector3(4f, 0.5f, 0f), handles.Rect(camera)!.Value.Pivot);
        handles.End();
        Assert.False(handles.Dragging);

        handles.Frame(both, 2);
        AssertNear(new Vector3(4f, 0.5f, 0f), handles.Rect(camera)!.Value.Pivot);

        // Moved, the pivot goes with them.
        HandlePlacement[] moved = [Mesh(1, Vector3.UnitY, Vector3.Zero, new Vector3(1f)), Mesh(2, new Vector3(4f, 1f, 0f), Vector3.Zero, new Vector3(1f))];
        handles.Frame(moved, 2);
        AssertNear(new Vector3(4f, 1.5f, 0f), handles.Rect(camera)!.Value.Pivot);

        // Near a corner, a side's middle or the middle, it keeps to it; Escape leaves it where it was.
        frame = handles.Frame(both, 2)!.Value;
        Assert.True(handles.Begin(HandlePart.RectPivot, Screen(camera, new Vector3(4f, 0.5f, 0f)), frame, both, camera, Size, false));
        handles.DragRectTo(Screen(camera, new Vector3(4.95f, 1.05f, 0f)), camera, Size, false, false);
        AssertNear(new Vector3(5f, 1f, 0f), handles.Rect(camera)!.Value.Pivot);
        handles.Cancel();
        AssertNear(new Vector3(4f, 0.5f, 0f), handles.Rect(camera)!.Value.Pivot);

        // Turned about it.
        frame = handles.Frame(both, 2)!.Value;
        Vector3 outside = new(5.2f, 1.2f, 0f);
        Assert.Equal(HandlePart.RectTurn, handles.Point(frame, camera, Size, Screen(camera, outside), false));
        Assert.True(handles.Begin(HandlePart.RectTurn, Screen(camera, outside), frame, both, camera, Size, false));
        Assert.Equal("rotate", handles.RectDone);
        Vector3 pivot = new(4f, 0.5f, 0f);
        Vector3 quarter = pivot + new Vector3(-(outside - pivot).Y, (outside - pivot).X, 0f);
        RectState turned = handles.DragRectTo(Screen(camera, quarter), camera, Size, false, false);
        AssertNear(new Vector3(4.5f, -3.5f, 0f), turned.Placed[0].Translation);
        handles.End();

        // Something else picked, or the pivot mode changed, and it is forgotten.
        handles.Frame([cube], 1);
        AssertNear(Vector3.Zero, handles.Rect(camera)!.Value.Pivot);
        handles.Frame(both, 2);
        AssertNear(new Vector3(2f, 0f, 0f), handles.Rect(camera)!.Value.Pivot);

        Assert.True(handles.Begin(HandlePart.RectPivot, Screen(camera, new Vector3(2f, 0f, 0f)), frame, both, camera, Size, false));
        handles.DragRectTo(Screen(camera, new Vector3(3f, 0.3f, 0f)), camera, Size, false, false);
        handles.End();
        handles.TogglePivot();
        AssertNear(new Vector3(4f, 0f, 0f), handles.Rect(camera)!.Value.Pivot);
    }

    /// <summary>
    /// The tools are not changed while the rectangle is held, and the inside held without the
    /// pointer moving says it has not moved, which the panel takes for a click.
    /// </summary>
    [Fact]
    public void WhileTheRectangleIsHeldTheToolStays()
    {
        FlyCamera camera = Front();
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Rect);
        HandlePlacement[] cube = [Mesh(1, Vector3.Zero, Vector3.Zero, new Vector3(1f))];
        HandleFrame frame = handles.Frame(cube, 1)!.Value;
        Vector2 inside = Screen(camera, new Vector3(0.5f, 0.5f, 0f));

        Assert.Equal(HandlePart.RectInside, handles.Point(frame, camera, Size, inside, false));
        Assert.True(handles.Begin(HandlePart.RectInside, inside, frame, cube, camera, Size, false));
        Assert.False(handles.Begin(HandlePart.RectInside, inside, frame, cube, camera, Size, false));
        Assert.Equal(HandlePart.None, handles.Point(frame, camera, Size, inside, false));
        Assert.Equal("move", handles.RectDone);
        handles.Choose(SceneTool.Move);
        handles.TogglePivot();
        handles.ToggleSpace();
        Assert.Equal((SceneTool.Rect, PivotMode.Center, PivotRotation.Local), (handles.Tool, handles.Pivot, handles.Space));

        Assert.Same(handles.RectBefore, handles.DragRectTo(inside + Vector2.One, camera, Size, false, false));
        Assert.False(handles.RectMoving);
        Assert.Equal(new Placed(1, Vector3.Zero, Quaternion.Identity, Vector3.One), Assert.Single(handles.Before));
        Assert.Equal(new HandleFrame(Vector3.Zero, Quaternion.Identity), handles.Frame(cube, 1));
        handles.DragRectTo(inside + new Vector2(10f, 0f), camera, Size, false, false);
        Assert.True(handles.RectMoving);
        handles.End();
        Assert.False(handles.RectMoving);
        Assert.Same(RectState.None, handles.RectBefore);
        Assert.Empty(handles.Before);
        Assert.Same(RectState.None, handles.DragRectTo(inside, camera, Size, false, false));

        // Another tool takes no part of the rectangle.
        handles.Choose(SceneTool.Scale);
        Assert.Null(handles.Resizes(camera, Size));
    }

    /// <summary>
    /// What is drawn: its outline, a dot at each corner and side, and its pivot's circle and dot, in
    /// blue, the part under the pointer or held in yellow; a curved arrow by a corner just outside
    /// which turns it; all of it faded as the plane turns edge on.
    /// </summary>
    [Fact]
    public void TheRectangleIsDrawnWithItsDotsAndItsPivot()
    {
        FlyCamera camera = Front();
        RectShape rect = RectOf(camera, PivotMode.Center, null, Sprite(1, Vector3.Zero, new Vector2(4f, 2f)));

        var strokes = new List<HandleStroke>();
        SceneRect.Draw(rect, camera, Size, HandlePart.None, 0, strokes);
        Assert.Equal(11, strokes.Count);
        Assert.Equal(StrokeKind.Line, strokes[0].Kind);
        Assert.Equal(5, strokes[0].Points.Count);
        Assert.Equal(strokes[0].Points[0], strokes[0].Points[4]);
        Assert.Equal(Screen(camera, new Vector3(-2f, -1f, 0f)), strokes[0].Points[0]);
        Assert.Equal(9, strokes.Count(stroke => stroke.Kind == StrokeKind.Fill));
        Assert.All(strokes, stroke => Assert.Equal(SceneRect.RectColor, stroke.Color));

        strokes.Clear();
        SceneRect.Draw(rect, camera, Size, HandlePart.RectTopRight, 0, strokes);
        HandleStroke lit = Assert.Single(strokes, stroke => stroke.Color == SceneHandles.SelectedColor);
        AssertNear(Screen(camera, new Vector3(2f, 1f, 0f)), (lit.Points[0] + lit.Points[2]) / 2f);

        strokes.Clear();
        SceneRect.Draw(rect, camera, Size, HandlePart.RectPivot, 0, strokes);
        Assert.Equal(2, strokes.Count(stroke => stroke.Color == SceneHandles.SelectedColor));

        strokes.Clear();
        SceneRect.Draw(rect, camera, Size, HandlePart.RectTurn, 2, strokes);
        Assert.Equal(12, strokes.Count);
        Vector2 corner = Screen(camera, new Vector3(2f, 1f, 0f));
        Assert.All(strokes[^1].Points, point => Assert.Equal(SceneRect.TurnReach * 0.75f, Vector2.Distance(point, corner), 3));
        Assert.All(strokes[^1].Points, point => Assert.True(point.X > corner.X - 1e-3f && point.Y < corner.Y + 1e-3f, $"{point} is not outside the top right corner"));
        AssertNear(corner + new Vector2(0f, -SceneRect.TurnReach * 0.75f), strokes[^1].Points[0]);
        AssertNear(corner + new Vector2(SceneRect.TurnReach * 0.75f, 0f), strokes[^1].Points[^1]);

        strokes.Clear();
        SceneRect.Draw(rect with { Shown = 0.5f }, camera, Size, HandlePart.None, 0, strokes);
        Assert.All(strokes, stroke => Assert.Equal(SceneRect.RectColor.W * 0.5f, stroke.Color.W, 5));

        // Through the handles, for the tool.
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Rect);
        HandlePlacement[] sprite = [Sprite(1, Vector3.Zero, new Vector2(4f, 2f))];
        HandleFrame frame = handles.Frame(sprite, 1)!.Value;
        Assert.Equal(11, handles.Draw(frame, camera, Size, false).Count);
        handles.Point(frame, camera, Size, Screen(camera, new Vector3(2f, 1f, 0f)), false);
        Assert.Single(handles.Draw(frame, camera, Size, false), stroke => stroke.Color == SceneHandles.SelectedColor);
        handles.PointNowhere();
        Assert.Empty(new SceneHandles { Tool = SceneTool.Rect }.Draw(frame, camera, Size, false));
    }

    /// <summary>
    /// A corner or a side under the pointer, or held, says which way it makes the rectangle bigger on
    /// the screen, for the cursor: a corner along both its sides, however wide the rectangle is.
    /// </summary>
    [Fact]
    public void ACornerOrASideSaysWhichWayItResizes()
    {
        FlyCamera camera = Front();
        RectShape rect = RectOf(camera, PivotMode.Center, null, Sprite(1, Vector3.Zero, new Vector2(4f, 2f)));

        Vector2 Way(HandlePart part) => Vector2.Normalize(SceneRect.Resizes(rect, camera, Size, part)!.Value);
        AssertNear(Vector2.Normalize(new Vector2(1f, -1f)), Way(HandlePart.RectTopRight));
        AssertNear(Vector2.Normalize(new Vector2(-1f, 1f)), Way(HandlePart.RectBottomLeft));
        AssertNear(new Vector2(1f, 0f), Way(HandlePart.RectRight));
        AssertNear(new Vector2(0f, -1f), Way(HandlePart.RectTop));
        Assert.Null(SceneRect.Resizes(rect, camera, Size, HandlePart.RectInside));
        Assert.Null(SceneRect.Resizes(rect, camera, Size, HandlePart.X));

        RectShape wide = RectOf(camera, PivotMode.Center, null, Sprite(1, Vector3.Zero, new Vector2(16f, 1f)));
        AssertNear(Vector2.Normalize(new Vector2(1f, -1f)), Vector2.Normalize(SceneRect.Resizes(wide, camera, Size, HandlePart.RectTopRight)!.Value));

        var handles = new SceneHandles();
        handles.Choose(SceneTool.Rect);
        HandlePlacement[] sprite = [Sprite(1, Vector3.Zero, new Vector2(4f, 2f))];
        HandleFrame frame = handles.Frame(sprite, 1)!.Value;
        handles.Point(frame, camera, Size, Screen(camera, new Vector3(-2f, 0f, 0f)), false);
        AssertNear(new Vector2(-1f, 0f), Vector2.Normalize(handles.Resizes(camera, Size)!.Value));
    }

    /// <summary>A size, as a sprite's <c>SpriteSize</c> is written: both numbers, or <c>null</c>.</summary>
    [Fact]
    public void ASizeIsWrittenAsTheEngineWritesOne()
    {
        Assert.Equal("[2.5,128]", SceneRect.SizeJson(new Vector2(2.5f, 128f)));
        Assert.Equal("null", SceneRect.SizeJson(null));
    }

    /// <summary>What a test's plugin keeps the size of a sprite's, as a collider does.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Hug
    {
        public float Width;
        public float Height;
    }

    /// <summary>
    /// Against a world: a sprite drawn as it is, Simple, its corner dragged, is given a size, its
    /// scale left alone, and what follows its size on it follows, a step at a time, as one entry;
    /// undone, both are as they were; and a size typed in its section is followed too.
    /// </summary>
    [Fact]
    public void ASimpleSpriteIsResizedByItsSizeAndWhatFollowsItFollows()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        ComponentType<Hug> hug = world.RegisterComponent<Hug>([new ComponentFieldSpec("Width", 0, FieldKind.F32, 1), new ComponentFieldSpec("Height", 4, FieldKind.F32, 1)], [], "Hug");
        using var plugins = new Schedule(world);
        plugins.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref Hug held) =>
        {
            held.Width *= to.X / from.X;
            held.Height *= to.Y / from.Y;
        });

        var editor = new EditorViewModel(new Immediately(world));
        ulong sprite = 0;
        editor.Maker = (into, document) => sprite = SceneFile.Apply(into, document).Entities[0];
        editor.Refresh();
        editor.Show();

        // Made where the Scene view looks: the origin.
        editor.Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, FlyCamera.DefaultSize, instant: true);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        world.AddComponent(sprite, hug.Id);
        var one = new Hug { Width = 1f, Height = 1f };
        world.WriteComponent(sprite, hug.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<Hug>(in one)));
        editor.Select(sprite);
        editor.Refresh();
        editor.Show();
        world.RunBevyFrame();

        Hug Held()
        {
            Span<byte> bytes = stackalloc byte[8];
            world.ReadComponent(sprite, hug.Id, bytes);
            return MemoryMarshal.Read<Hug>(bytes);
        }

        var overlay = new WorldOverlay(world);
        FlyCamera camera = Looking(new Vector3(0f, 0f, 3.125f), Vector3.Zero);
        SceneHandles handles = editor.Scene.Handles;
        handles.Choose(SceneTool.Rect);
        IReadOnlyList<HandlePlacement> placed = overlay.Placements([sprite]);
        HandleFrame frame = handles.Frame(placed, sprite)!.Value;
        Vector2 corner = Screen(camera, new Vector3(0.5f, 0.5f, 0f));
        Assert.True(handles.Begin(HandlePart.RectTopRight, corner, frame, placed, camera, Size, false));
        for (int step = 1; step <= 3; step++)
        {
            RectState done = handles.DragRectTo(Screen(camera, new Vector3(0.5f + (step * 0.25f), 0.5f, 0f)), camera, Size, false, false);
            Assert.True(editor.SceneActions.Rected(overlay, handles.RectBefore, done, handles.RectDone));
            editor.History.Hold(1);
        }

        handles.End();
        editor.History.Hold(0);

        var size = (JsonArray)JsonNode.Parse(overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value)!;
        AssertNear(new Vector2(1.75f, 1f), new Vector2((float)size[0]!, (float)size[1]!));
        Assert.Equal((1f, 1f), (world.ReadTransform(sprite)!.Value.ScaleX, world.ReadTransform(sprite)!.Value.ScaleY));
        AssertNear(new Vector2(1.75f, 1f), new Vector2(Held().Width, Held().Height));

        editor.History.Undo.Execute();
        Assert.Equal("null", overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value);
        AssertNear(new Vector2(1f, 1f), new Vector2(Held().Width, Held().Height));

        // Typed in its section: followed as well.
        editor.Show();
        var row = (SpriteSizeRow)Assert.Single(editor.Inspector.Sections, section => section.Title == "Sprite").Rows![4];
        row.Set(1, 2);
        AssertNear(new Vector2(1f, 2f), new Vector2(Held().Width, Held().Height));
    }

    /// <summary>
    /// Against a world: a sprite drawn Sliced, its corner dragged, is given a size at once, its scale
    /// left alone, as one entry named for it; Ctrl+Z gives it its image's size again. Its pivot
    /// dragged to a corner moves its Anchor and its position, as one entry. Escape leaves nothing to
    /// undo, and something gone is not changed.
    /// </summary>
    [Fact]
    public void ADragOfTheRectIsOneUndoWithTheSpritesSizeAndPivot()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        ulong sprite = 0;
        editor.Maker = (into, document) => sprite = SceneFile.Apply(into, document).Entities[0];
        editor.Refresh();
        editor.Show();

        // Made where the Scene view looks: the origin.
        editor.Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, FlyCamera.DefaultSize, instant: true);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        editor.Select(sprite);
        editor.Refresh();
        editor.Show();
        world.RunBevyFrame();

        var overlay = new WorldOverlay(world);
        var mode = (ChoiceRow)Assert.Single(editor.Inspector.Sections, section => section.Title == "Sprite").Rows![3];
        Assert.True(mode.Choice.Choose("Sliced"));
        world.RunBevyFrame();

        FlyCamera camera = Looking(new Vector3(0f, 0f, 3.125f), Vector3.Zero);
        SceneHandles handles = editor.Scene.Handles;
        handles.Choose(SceneTool.Rect);
        IReadOnlyList<HandlePlacement> placed = overlay.Placements([sprite]);
        Assert.Equal(PlacedSprite.Sprite | PlacedSprite.SizedDraw, placed[0].Sprite);
        HandleFrame frame = handles.Frame(placed, sprite)!.Value;
        RectShape rect = handles.Rect(camera)!.Value;
        AssertNear(new Vector2(0.5f), rect.Half);
        Assert.Equal("null", overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value);

        int made = editor.History.Count;
        Vector2 corner = Screen(camera, new Vector3(0.5f, 0.5f, 0f));
        Assert.Equal(HandlePart.RectTopRight, handles.Point(frame, camera, Size, corner, false));
        Assert.True(handles.Begin(HandlePart.RectTopRight, corner, frame, placed, camera, Size, false));
        for (int step = 1; step <= 3; step++)
        {
            RectState done = handles.DragRectTo(Screen(camera, new Vector3(0.5f + (step * 0.25f), 0.5f, 0f)), camera, Size, false, false);
            Assert.True(editor.SceneActions.Rected(overlay, handles.RectBefore, done, handles.RectDone));
            editor.History.Hold(1);
        }

        handles.End();
        editor.History.Hold(0);

        var size = (JsonArray)JsonNode.Parse(overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value)!;
        AssertNear(new Vector2(1.75f, 1f), new Vector2((float)size[0]!, (float)size[1]!));
        Transform moved = world.ReadTransform(sprite)!.Value;
        AssertNear(new Vector3(0.375f, 0f, 0f), new Vector3(moved.TranslationX, moved.TranslationY, moved.TranslationZ));
        Assert.Equal((1f, 1f), (moved.ScaleX, moved.ScaleY));
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo resize Square", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal("null", overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value);
        Assert.Equal(0f, world.ReadTransform(sprite)!.Value.TranslationX);
        world.RunBevyFrame();

        // Its pivot to its top left corner.
        placed = overlay.Placements([sprite]);
        frame = handles.Frame(placed, sprite)!.Value;
        Vector2 middle = Screen(camera, Vector3.Zero);
        Assert.Equal(HandlePart.RectPivot, handles.Point(frame, camera, Size, middle, false));
        Assert.True(handles.Begin(HandlePart.RectPivot, middle, frame, placed, camera, Size, false));
        Assert.True(editor.SceneActions.Rected(overlay, handles.RectBefore, handles.DragRectTo(Screen(camera, new Vector3(-0.49f, 0.49f, 0f)), camera, Size, false, false), handles.RectDone));
        editor.History.Hold(1);
        handles.End();
        editor.History.Hold(0);

        Assert.Equal(-0.5f, overlay.Field(sprite, "Anchor", "0.x")!.Value.Value.Number, 5);
        Assert.Equal(0.5f, overlay.Field(sprite, "Anchor", "0.y")!.Value.Value.Number, 5);
        moved = world.ReadTransform(sprite)!.Value;
        AssertNear(new Vector3(-0.5f, 0.5f, 0f), new Vector3(moved.TranslationX, moved.TranslationY, moved.TranslationZ));
        Assert.Equal("Undo move the pivot of Square", editor.History.UndoName);
        Assert.Equal(made + 1, editor.History.Count);

        editor.History.Undo.Execute();
        Assert.Equal(0f, overlay.Field(sprite, "Anchor", "0.x")!.Value.Value.Number, 5);
        Assert.Equal(0f, world.ReadTransform(sprite)!.Value.TranslationX);
        world.RunBevyFrame();

        // Taken back by Escape: nothing to undo.
        placed = overlay.Placements([sprite]);
        frame = handles.Frame(placed, sprite)!.Value;
        Assert.True(handles.Begin(HandlePart.RectTopRight, corner, frame, placed, camera, Size, false));
        Assert.True(editor.SceneActions.Rected(overlay, handles.RectBefore, handles.DragRectTo(corner + new Vector2(30f, 0f), camera, Size, false, false), handles.RectDone));
        editor.History.Hold(1);
        Assert.True(editor.SceneActions.Rected(overlay, handles.RectBefore, handles.RectBefore, handles.RectDone));
        handles.Cancel();
        editor.History.Hold(0);
        Assert.Equal("null", overlay.Choice(sprite, "SpriteSize", "size")!.Value.Value);
        Assert.Equal(made, editor.History.Count);

        // Something gone is not changed, and nothing is remembered.
        Assert.Null(overlay.Choice(sprite, "Transform", "size"));
        Assert.Null(overlay.Choice(sprite, "Sprite", "nowhere"));
        Assert.Null(overlay.Choice(sprite, "Nothing", "size"));
        CommandBuffer gone = world.CreateCommandBuffer();
        gone.Despawn(sprite);
        world.Apply(gone);
        Assert.False(editor.SceneActions.Rected(overlay, RectState.None, new RectState([new Placed(sprite, Vector3.One, Quaternion.Identity, Vector3.One)], []), "move"));
        Assert.False(editor.SceneActions.Rected(overlay, RectState.None, RectState.None, "move"));
        Assert.Equal(made, editor.History.Count);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
