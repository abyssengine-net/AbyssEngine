using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's move, rotate and scale handles: where a handle goes, which part of it the
/// pointer takes, and what a drag of each part does to what is picked.
/// </summary>
public sealed class SceneHandleTests
{
    private static readonly Vector2 Size = new(400f, 300f);

    private static readonly HandleFrame AtOrigin = new(Vector3.Zero, Quaternion.Identity);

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

    /// <summary>Above, to the right and in front of the origin, as a Scene view starts.</summary>
    private static FlyCamera Aside() => Looking(new Vector3(3f, 2.5f, 6f), Vector3.Zero);

    /// <summary>How big a handle at the origin is.</summary>
    private static float Handle(FlyCamera camera) => SceneLens.Across(camera, Vector3.Zero, Size, 80f);

    private static Vector2 Screen(FlyCamera camera, Vector3 point) => SceneLens.ToScreen(camera, point, Size)!.Value;

    /// <summary>The way a direction from the origin goes on the screen, one pixel long.</summary>
    private static Vector2 Toward(FlyCamera camera, Vector3 direction) =>
        Vector2.Normalize(Screen(camera, direction) - Screen(camera, Vector3.Zero));

    /// <summary>An entity placed as the engine places one: under <paramref name="parent"/>, the world's own axes if none.</summary>
    private static HandlePlacement At(
        ulong entity,
        Vector3 position,
        Quaternion? rotation = null,
        Vector3? scale = null,
        bool under = false,
        Affine? parent = null,
        (Vector3 Low, Vector3 High)? box = null)
    {
        Quaternion turned = rotation ?? Quaternion.Identity;
        Vector3 scaled = scale ?? Vector3.One;
        Affine above = parent ?? Affine.Identity;

        return new HandlePlacement
        {
            Entity = entity,
            UnderPicked = under,
            Bounded = box is not null,
            Translation = position,
            Rotation = turned,
            Scale = scaled,
            World = new Affine(
                above.Direction(Vector3.Transform(Vector3.UnitX, turned) * scaled.X),
                above.Direction(Vector3.Transform(Vector3.UnitY, turned) * scaled.Y),
                above.Direction(Vector3.Transform(Vector3.UnitZ, turned) * scaled.Z),
                above.Point(position)),
            Parent = above,
            Low = box?.Low ?? Vector3.Zero,
            High = box?.High ?? Vector3.Zero,
        };
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, float within = 1e-4f) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    /// <summary>Two rotations the same, either sign.</summary>
    private static void AssertSameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"expected {expected}, got {actual}");

    /// <summary>
    /// The handle is at the middle of what is picked draws, one drawing nothing counting as where it
    /// is, or at the entity picked last, the last listed if that is not among them; turned as that
    /// is, or as the world is, and a scale handle on one entity alone as it is whichever; and nowhere
    /// with nothing it can move.
    /// </summary>
    [Fact]
    public void TheHandleIsAtTheMiddleOrAtThePickedLast()
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f);
        HandlePlacement boxed = At(1, Vector3.Zero, turned, box: (new Vector3(-1f), new Vector3(1f)));
        HandlePlacement bare = At(2, new Vector3(4f, 0f, 0f));
        HandlePlacement[] both = [boxed, bare];

        HandleFrame center = SceneHandles.FrameOf(SceneTool.Move, PivotMode.Center, PivotRotation.Local, both, 1)!.Value;
        AssertNear(new Vector3(1.5f, 0f, 0f), center.Position);
        AssertSameTurn(turned, center.Rotation);

        Assert.Equal(new HandleFrame(new Vector3(4f, 0f, 0f), Quaternion.Identity), SceneHandles.FrameOf(SceneTool.Move, PivotMode.Pivot, PivotRotation.Global, both, 2));
        Assert.Equal(new Vector3(4f, 0f, 0f), SceneHandles.FrameOf(SceneTool.Move, PivotMode.Pivot, PivotRotation.Local, both, 99)!.Value.Position);

        HandlePlacement under = At(3, new Vector3(9f, 0f, 0f), under: true);
        AssertSameTurn(turned, SceneHandles.FrameOf(SceneTool.Scale, PivotMode.Pivot, PivotRotation.Global, [boxed, under], 1)!.Value.Rotation);
        Assert.Equal(Quaternion.Identity, SceneHandles.FrameOf(SceneTool.Scale, PivotMode.Pivot, PivotRotation.Global, both, 1)!.Value.Rotation);
        Assert.Equal(Quaternion.Identity, SceneHandles.FrameOf(SceneTool.Move, PivotMode.Pivot, PivotRotation.Global, [boxed, under], 1)!.Value.Rotation);

        Assert.Null(SceneHandles.FrameOf(SceneTool.Move, PivotMode.Center, PivotRotation.Local, [under], 3));
        Assert.Null(SceneHandles.FrameOf(SceneTool.Move, PivotMode.Center, PivotRotation.Local, [], 0));
    }

    /// <summary>
    /// How something is turned is taken out of where it is, scaled or mirrored, as glam takes it out;
    /// flattened along one axis it is still turned, and with no size it is not.
    /// </summary>
    [Fact]
    public void HowSomethingIsTurnedIsTakenOutOfWhereItIs()
    {
        var turned = Quaternion.CreateFromYawPitchRoll(0.4f, -0.3f, 0.2f);
        Vector3 x = Vector3.Transform(Vector3.UnitX, turned);
        Vector3 y = Vector3.Transform(Vector3.UnitY, turned);
        Vector3 z = Vector3.Transform(Vector3.UnitZ, turned);

        AssertSameTurn(turned, SceneHandles.RotationOf(new Affine(x * 2f, y * 3f, z * 0.5f, Vector3.One)));
        AssertSameTurn(turned, SceneHandles.RotationOf(new Affine(x * -2f, y, z, Vector3.Zero)));
        AssertSameTurn(turned, SceneHandles.RotationOf(new Affine(Vector3.Zero, y, z, Vector3.Zero)));
        Assert.Equal(Quaternion.Identity, SceneHandles.RotationOf(new Affine(Vector3.Zero, Vector3.Zero, z, Vector3.Zero)));
    }

    /// <summary>
    /// The part under the pointer is the nearest within five pixels: an arrow anywhere along it, its
    /// cone included; a square across two axes inside it; nothing far off; with Shift, the square in
    /// the middle. Turning, a circle where it shows and the inside of them in the middle; scaling, a
    /// cube at an axis's end and the cube in the middle.
    /// </summary>
    [Fact]
    public void ThePartUnderThePointerIsTheNearest()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);

        Assert.Equal(HandlePart.X, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.UnitX * handle * 0.5f), false));
        Assert.Equal(HandlePart.Y, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.UnitY * handle * 0.5f), false));
        Assert.Equal(HandlePart.Z, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.UnitZ * handle * 0.5f), false));
        Assert.Equal(HandlePart.X, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.UnitX * handle * 1.05f), false));
        Assert.Equal(HandlePart.X, handles.Hover);

        // The camera is on the positive side of every axis, so every square is too.
        Assert.Equal(HandlePart.PlaneXY, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(0.125f, 0.125f, 0f) * handle), false));
        Assert.Equal(HandlePart.PlaneYZ, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(0f, 0.125f, 0.125f) * handle), false));
        Assert.Equal(HandlePart.PlaneZX, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(0.125f, 0f, 0.125f) * handle), false));
        Assert.Equal(HandlePart.None, handles.Point(AtOrigin, camera, Size, new Vector2(5f, 5f), false));

        // At the middle every arrow is as near; the one nearest the camera, drawn last, is taken.
        Assert.Equal(HandlePart.Z, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.Zero), false));
        Assert.Equal(HandlePart.Free, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.Zero), true));

        handles.Choose(SceneTool.Rotate);
        Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
        Assert.Equal(HandlePart.Y, handles.Point(AtOrigin, camera, Size, Screen(camera, front), false));
        Assert.Equal(HandlePart.Free, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.Zero), false));

        handles.Choose(SceneTool.Scale);
        Assert.Equal(HandlePart.Free, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.Zero), false));
        Assert.Equal(HandlePart.X, handles.Point(AtOrigin, camera, Size, Screen(camera, Vector3.UnitX * handle), false));

        handles.PointNowhere();
        Assert.Equal(HandlePart.None, handles.Hover);
    }

    /// <summary>
    /// The squares across two axes are on the side of each axis the camera is on: from below, behind
    /// and to the left, across the negative X and Z.
    /// </summary>
    [Fact]
    public void TheSquaresFaceTheCamera()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Looking(new Vector3(-3f, 2.5f, -6f), Vector3.Zero);
        float handle = Handle(camera);

        Assert.Equal(HandlePart.PlaneZX, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(-0.125f, 0f, -0.125f) * handle), false));
        Assert.Equal(HandlePart.PlaneXY, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(-0.125f, 0.125f, 0f) * handle), false));
        Assert.NotEqual(HandlePart.PlaneZX, handles.Point(AtOrigin, camera, Size, Screen(camera, new Vector3(0.125f, 0f, 0.125f) * handle), false));
    }

    /// <summary>
    /// A circle is taken a little way off it, as it counts a third as far as it is; only on the half
    /// toward the camera, the other half the inside of the circles; and the circle round the view is a
    /// tenth bigger than the others.
    /// </summary>
    [Fact]
    public void ACircleIsTakenOnItsNearHalf()
    {
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Rotate);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector3 toward = Vector3.Normalize(new Vector3(3f, 0f, 6f));
        Vector2 middle = Screen(camera, Vector3.Zero);
        Vector2 front = Screen(camera, toward * handle);

        Assert.Equal(HandlePart.Y, handles.Point(AtOrigin, camera, Size, front + (Vector2.Normalize(middle - front) * 10f), false));
        Assert.NotEqual(HandlePart.Y, handles.Point(AtOrigin, camera, Size, Screen(camera, -toward * handle), false));

        Vector3 right = Vector3.Transform(Vector3.UnitX, camera.Rotation);
        float pixels = Vector2.Distance(middle, Screen(camera, right * handle));
        Assert.Equal(HandlePart.View, handles.Point(AtOrigin, camera, Size, middle + new Vector2(0f, -1.1f * pixels), false));
        Assert.NotEqual(HandlePart.View, handles.Point(AtOrigin, camera, Size, middle + new Vector2(0f, -1.4f * pixels), false));
    }

    /// <summary>
    /// Each part is sized in handles: an arrow's line to nine tenths of a handle and its cone's tip
    /// past a handle; a square a quarter of a handle across; with Shift, the square in the middle
    /// three twentieths of a handle out each way; and the scale handle's cubes a tenth and three
    /// twentieths of a handle across.
    /// </summary>
    [Fact]
    public void EachPartIsSizedInHandles()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 middle = Screen(camera, Vector3.Zero);
        IReadOnlyList<HandleStroke> move = handles.Draw(AtOrigin, camera, Size, false);

        HandleStroke line = Assert.Single(move, stroke => stroke.Kind == StrokeKind.Line && stroke.Color == SceneHandles.XColor && stroke.Points.Count == 2);
        Assert.True(Vector2.Distance(Screen(camera, Vector3.UnitX * handle * 0.9f), line.Points[1]) < 0.01f, $"{line.Points[1]}");

        HandleStroke cone = Assert.Single(move, stroke => stroke.Kind == StrokeKind.Fill && stroke.Color == SceneHandles.XColor);
        float tip = cone.Points.Max(point => Vector2.Distance(point, middle));
        Assert.True(MathF.Abs(tip - Vector2.Distance(middle, Screen(camera, Vector3.UnitX * handle * 1.14f))) < 0.01f, $"{tip}");

        HandleStroke square = Assert.Single(move, stroke => stroke.Kind == StrokeKind.Fill && stroke.Color == SceneHandles.ZColor with { W = 0.93f * 0.1f });
        Assert.Contains(square.Points, point => Vector2.Distance(point, Screen(camera, new Vector3(0.25f, 0.25f, 0f) * handle)) < 0.01f);

        Vector3 right = Vector3.Transform(Vector3.UnitX, camera.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, camera.Rotation);
        HandleStroke free = Assert.Single(handles.Draw(AtOrigin, camera, Size, true), stroke => stroke.Color == SceneHandles.CenterColor);
        Assert.Contains(free.Points, point => Vector2.Distance(point, Screen(camera, (right + up) * handle * 0.15f)) < 0.01f);

        handles.Choose(SceneTool.Scale);
        IReadOnlyList<HandleStroke> scale = handles.Draw(AtOrigin, camera, Size, false);
        float CubeAcross(Vector4 color) =>
            Assert.Single(scale, stroke => stroke.Kind == StrokeKind.Fill && stroke.Color == color).Points.Max(point => point.X)
            - Assert.Single(scale, stroke => stroke.Kind == StrokeKind.Fill && stroke.Color == color).Points.Min(point => point.X);

        float unit = Vector2.Distance(middle, Screen(camera, right * handle));
        Assert.InRange(CubeAcross(SceneHandles.CenterColor) / unit, 0.15f, 0.3f);
        Assert.InRange(CubeAcross(SceneHandles.XColor) / unit, 0.1f, 0.2f);
    }

    /// <summary>
    /// A square or the middle square pressed and not moved moves nothing, wherever on it the pointer
    /// took it; and what an arrow does not move along stays to the last digit.
    /// </summary>
    [Fact]
    public void WhatIsTakenDoesNotJump()
    {
        FlyCamera camera = Aside();
        float handle = Handle(camera);

        var square = new SceneHandles();
        Vector2 inSquare = Screen(camera, new Vector3(0.1f, 0.15f, 0f) * handle);
        Assert.True(square.Begin(HandlePart.PlaneXY, inSquare, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Assert.Equal(Vector3.Zero, Assert.Single(square.DragTo(inSquare, camera, Size)).Translation);

        var free = new SceneHandles();
        Vector2 nearMiddle = Screen(camera, Vector3.Zero) + new Vector2(3f, 2f);
        Assert.True(free.Begin(HandlePart.Free, nearMiddle, AtOrigin, [At(7, Vector3.Zero)], camera, Size, true));
        free.DragTo(nearMiddle, camera, Size);
        AssertNear(Vector3.Zero, free.Frame([], 0)!.Value.Position, 1e-5f);

        var arrow = new SceneHandles { Pivot = PivotMode.Pivot };
        var odd = new Vector3(0.25f, 0.333333f, 0.777777f);
        var frame = new HandleFrame(odd, Quaternion.Identity);
        float near = SceneLens.Across(camera, odd, Size, 80f);
        Vector2 taken = Screen(camera, odd + (Vector3.UnitX * near * 0.5f));
        Assert.True(arrow.Begin(HandlePart.X, taken, frame, [At(7, odd)], camera, Size, false));
        Placed moved = Assert.Single(arrow.DragTo(taken + (Toward(camera, Vector3.UnitX) * 30f), camera, Size));
        Assert.Equal((0.333333f, 0.777777f), (moved.Translation.Y, moved.Translation.Z));
    }

    /// <summary>
    /// A circle turns thirty degrees for each length of its radius the pointer goes along where it
    /// was taken, as the line looks on the screen; the turn is written from the parent's own; and the
    /// inside turns a degree a pixel about the line across the way the pointer went, the side toward
    /// the camera following it.
    /// </summary>
    [Fact]
    public void ATurnIsThirtyDegreesARadiusAndFromTheParent()
    {
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector3 toward = Vector3.Normalize(new Vector3(3f, 0f, 6f));
        Vector3 grab = toward * handle;
        Vector3 along = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, -grab));

        var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Global };
        handles.Choose(SceneTool.Rotate);
        Assert.True(handles.Begin(HandlePart.Y, Screen(camera, grab), AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Vector2 step = Screen(camera, grab + along) - Screen(camera, grab);
        Quaternion turned = Assert.Single(handles.DragTo(Screen(camera, grab) + (Vector2.Normalize(step) * 20f), camera, Size)).Rotation;

        float expected = 20f / step.Length() / handle * 30f;
        float degrees = 2f * MathF.Acos(Math.Clamp(MathF.Abs(turned.W), 0f, 1f)) * 180f / MathF.PI;
        Assert.True(MathF.Abs(degrees - expected) < 0.01f, $"{degrees} against {expected}");
        handles.End();

        // Under a parent turned a quarter about X, the same turn in the world is written from it.
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        var parent = new Affine(Vector3.Transform(Vector3.UnitX, quarter), Vector3.Transform(Vector3.UnitY, quarter), Vector3.Transform(Vector3.UnitZ, quarter), Vector3.Zero);
        Assert.True(handles.Begin(HandlePart.Y, Screen(camera, grab), AtOrigin, [At(8, Vector3.Zero, parent: parent)], camera, Size, false));
        Quaternion own = Assert.Single(handles.DragTo(Screen(camera, grab) + (Vector2.Normalize(step) * 20f), camera, Size)).Rotation;
        AssertSameTurn(Quaternion.Inverse(quarter) * turned * quarter, own);
        handles.End();

        var inside = new SceneHandles();
        inside.Choose(SceneTool.Rotate);
        Vector2 middle = Screen(camera, Vector3.Zero);
        Assert.True(inside.Begin(HandlePart.Free, middle, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Quaternion spun = Assert.Single(inside.DragTo(middle + new Vector2(20f, 0f), camera, Size)).Rotation;

        Vector3 up = Vector3.Transform(Vector3.UnitY, camera.Rotation);
        float spunDegrees = 2f * MathF.Acos(Math.Clamp(MathF.Abs(spun.W), 0f, 1f)) * 180f / MathF.PI;
        Assert.True(MathF.Abs(spunDegrees - 20f) < 0.01f, $"{spunDegrees}");
        Assert.True(MathF.Abs(MathF.Abs(Vector3.Dot(Vector3.Normalize(new Vector3(spun.X, spun.Y, spun.Z)), up)) - 1f) < 1e-4f, $"{spun}");

        Vector3 near = Vector3.Normalize(camera.Position) * 0.5f;
        Assert.True(Screen(camera, Vector3.Transform(near, spun)).X > Screen(camera, near).X, $"{spun}");
    }

    /// <summary>
    /// An arrow moves what is picked along its axis and no other, from where the pointer took it
    /// rather than jumping there, rounded to the decimals a pixel's worth of the drag has.
    /// </summary>
    [Fact]
    public void AnArrowMovesWhatIsPickedAlongItsAxis()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);

        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Assert.True(handles.Dragging);
        Assert.Equal(HandlePart.X, handles.Held);
        Assert.Equal([new Placed(7, Vector3.Zero, Quaternion.Identity, Vector3.One)], handles.Before);

        Placed still = Assert.Single(handles.DragTo(taken, camera, Size));
        Assert.Equal(Vector3.Zero, still.Translation);

        Placed moved = Assert.Single(handles.DragTo(taken + (Toward(camera, Vector3.UnitX) * 40f), camera, Size));
        Assert.Equal(7UL, moved.Entity);
        Assert.InRange(moved.Translation.X, 0.3f, 3f);
        Assert.Equal((0f, 0f), (moved.Translation.Y, moved.Translation.Z));

        HandleFrame now = handles.Frame([], 0)!.Value;
        float pixel = SceneLens.Across(camera, now.Position, Size, 80f) / 80f;
        Assert.True(MathF.Abs(now.Position.X - moved.Translation.X) <= pixel, $"{now.Position.X} and {moved.Translation.X}");
        Assert.Equal(Steps.Round(moved.Translation.X, pixel), moved.Translation.X, 6);

        handles.End();
        Assert.False(handles.Dragging);
        Assert.Empty(handles.DragTo(taken, camera, Size));
    }

    /// <summary>A square moves what is picked across its two axes and not along the third.</summary>
    [Fact]
    public void ASquareMovesAcrossItsTwoAxes()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, new Vector3(0.125f, 0.125f, 0f) * handle);

        Assert.True(handles.Begin(HandlePart.PlaneXY, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Placed moved = Assert.Single(handles.DragTo(taken + new Vector2(30f, -20f), camera, Size));

        Assert.NotEqual(0f, moved.Translation.X);
        Assert.NotEqual(0f, moved.Translation.Y);
        Assert.Equal(0f, moved.Translation.Z);
    }

    /// <summary>
    /// The square in the middle, with Shift, moves what is picked across the view at the depth it
    /// was taken at: as far from the camera along the way it looks as before.
    /// </summary>
    [Fact]
    public void TheMiddleSquareMovesAcrossTheView()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.Rotation);

        Assert.True(handles.Begin(HandlePart.Free, Screen(camera, Vector3.Zero), AtOrigin, [At(7, Vector3.Zero)], camera, Size, true));
        handles.DragTo(Screen(camera, Vector3.Zero) + new Vector2(25f, 15f), camera, Size);

        Vector3 now = handles.Frame([], 0)!.Value.Position;
        Assert.NotEqual(Vector3.Zero, now);
        Assert.True(MathF.Abs(Vector3.Dot(now - camera.Position, forward) - Vector3.Dot(-camera.Position, forward)) < 1e-3f);
    }

    /// <summary>
    /// A move is written in the parent's space: a parent turned a quarter about the vertical and twice
    /// as big takes a move along the world's X as half as far along its own Z.
    /// </summary>
    [Fact]
    public void AMoveIsWrittenInTheParentsSpace()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var parent = new Affine(
            Vector3.Transform(Vector3.UnitX, quarter) * 2f,
            Vector3.Transform(Vector3.UnitY, quarter) * 2f,
            Vector3.Transform(Vector3.UnitZ, quarter) * 2f,
            Vector3.Zero);

        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);
        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero, parent: parent)], camera, Size, false));
        Placed moved = Assert.Single(handles.DragTo(taken + (Toward(camera, Vector3.UnitX) * 40f), camera, Size));

        float along = handles.Frame([], 0)!.Value.Position.X;
        Assert.True(along > 0.3f);
        Assert.True(MathF.Abs(moved.Translation.X) < 1e-4f, $"{moved.Translation}");
        Assert.Equal(0f, moved.Translation.Y);
        Assert.True(MathF.Abs(moved.Translation.Z - (along / 2f)) < 0.01f, $"{moved.Translation} for {along}");
    }

    /// <summary>
    /// What is under something else picked moves with it and is not moved itself; and several picked
    /// on their own are moved as far as each other.
    /// </summary>
    [Fact]
    public void WhatIsPickedTogetherMovesTogether()
    {
        var handles = new SceneHandles { Pivot = PivotMode.Pivot };
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);

        HandlePlacement[] picked = [At(1, Vector3.Zero), At(2, new Vector3(2f, 1f, 0f)), At(3, new Vector3(0f, 5f, 0f), under: true)];
        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, picked, camera, Size, false));
        IReadOnlyList<Placed> moved = handles.DragTo(taken + (Toward(camera, Vector3.UnitX) * 40f), camera, Size);

        Assert.Equal([1UL, 2UL], moved.Select(each => each.Entity));
        Assert.Equal(moved[0].Translation.X, moved[1].Translation.X - 2f, 5);
        Assert.Equal(1f, moved[1].Translation.Y);
    }

    /// <summary>
    /// A circle turns what is picked about its axis, where it is when the handle is at its pivot, and
    /// the pointer going along the circle turns it the way the pointer goes, thirty degrees for a
    /// radius's length.
    /// </summary>
    [Fact]
    public void ACircleTurnsWhatIsPickedAboutItsAxis()
    {
        var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Global };
        handles.Choose(SceneTool.Rotate);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
        Vector2 taken = Screen(camera, front);

        Assert.True(handles.Begin(HandlePart.Y, taken, AtOrigin, [At(7, new Vector3(0.25f, 0f, 0f))], camera, Size, false));
        Vector2 along = Vector2.Normalize(Screen(camera, Vector3.Transform(front, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.05f))) - taken);
        Placed turned = Assert.Single(handles.DragTo(taken + (along * 30f), camera, Size));

        Assert.Equal(new Vector3(0.25f, 0f, 0f), turned.Translation);
        Assert.True(MathF.Abs(turned.Rotation.X) < 1e-5f && MathF.Abs(turned.Rotation.Z) < 1e-5f, $"{turned.Rotation}");

        // Turned the way the pointer went: the point taken goes toward where the pointer is.
        Vector3 carried = Vector3.Transform(front, turned.Rotation);
        Assert.True(Vector2.Dot(Screen(camera, carried) - taken, along) > 0f, $"{turned.Rotation}");

        // Thirty degrees for a radius's length along the circle where it was taken.
        float degrees = 2f * MathF.Acos(Math.Clamp(MathF.Abs(turned.Rotation.W), 0f, 1f)) * 180f / MathF.PI;
        Assert.InRange(degrees, 1f, 60f);
    }

    /// <summary>
    /// Turned at the middle of what is picked, each goes round the middle and turns with it; at each
    /// one's pivot with the handle turned as it is, each turns about its own axis.
    /// </summary>
    [Fact]
    public void TurningAtTheMiddleTakesEachRoundIt()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        handles.Choose(SceneTool.Rotate);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
        Vector2 taken = Screen(camera, front);
        HandlePlacement[] picked = [At(1, new Vector3(-1f, 0f, 0f)), At(2, new Vector3(1f, 0f, 0f))];
        HandleFrame middle = handles.Frame(picked, 2)!.Value;
        AssertNear(Vector3.Zero, middle.Position);

        Assert.True(handles.Begin(HandlePart.Y, taken, middle, picked, camera, Size, false));
        IReadOnlyList<Placed> turned = handles.DragTo(taken + new Vector2(30f, 0f), camera, Size);

        Assert.Equal(1f, turned[0].Translation.Length(), 4);
        AssertNear(-turned[0].Translation, turned[1].Translation);
        Assert.NotEqual(-1f, turned[0].Translation.X);
        AssertSameTurn(turned[0].Rotation, turned[1].Rotation);
        handles.End();

        // Each about its own up, which for one lying on its side is the world's Z.
        var onItsSide = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        var own = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Local };
        own.Choose(SceneTool.Rotate);
        HandlePlacement lying = At(4, Vector3.Zero, onItsSide);
        HandleFrame its = own.Frame([lying], 4)!.Value;
        Vector3 rim = Vector3.Transform(Vector3.Normalize(new Vector3(1f, 0f, 1f)), onItsSide) * handle;

        Assert.True(own.Begin(HandlePart.Y, Screen(camera, rim), its, [lying], camera, Size, false));
        Placed spun = Assert.Single(own.DragTo(Screen(camera, rim) + new Vector2(0f, 30f), camera, Size));
        Quaternion by = Quaternion.Inverse(onItsSide) * spun.Rotation;
        Assert.True(MathF.Abs(by.X) < 1e-4f && MathF.Abs(by.Z) < 1e-4f && MathF.Abs(by.Y) > 1e-3f, $"{by}");
    }

    /// <summary>
    /// An axis of the scale handle scales what is picked along it, by as many handles as it is
    /// dragged, plus one; the cube in the middle scales it evenly, dragged up and to the right; and
    /// where it is stays.
    /// </summary>
    [Fact]
    public void TheScaleHandleScalesWhatIsPicked()
    {
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Scale);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        HandlePlacement cube = At(7, new Vector3(0.5f, 0f, 0f));
        HandleFrame frame = handles.Frame([cube], 7)!.Value;
        Vector2 end = Screen(camera, frame.Position + (Vector3.UnitX * handle));

        Assert.True(handles.Begin(HandlePart.X, end, frame, [cube], camera, Size, false));
        Placed stretched = Assert.Single(handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size));
        Assert.True(stretched.Scale.X > 1.1f, $"{stretched.Scale}");
        Assert.Equal((1f, 1f), (stretched.Scale.Y, stretched.Scale.Z));
        Assert.Equal(new Vector3(0.5f, 0f, 0f), stretched.Translation);
        handles.End();

        Vector2 middle = Screen(camera, frame.Position);
        Assert.True(handles.Begin(HandlePart.Free, middle, frame, [cube], camera, Size, false));
        Placed grown = Assert.Single(handles.DragTo(middle + new Vector2(20f, -20f), camera, Size));
        Assert.True(grown.Scale.X > 1.05f, $"{grown.Scale}");
        Assert.Equal(grown.Scale.X, grown.Scale.Y);
        Assert.Equal(grown.Scale.X, grown.Scale.Z);
    }

    /// <summary>
    /// Several scaled at the middle of what is picked go further from it as they grow; and each is
    /// scaled along its own axis nearest the handle's, so one turned a quarter has its Z scaled by the
    /// handle's X.
    /// </summary>
    [Fact]
    public void SeveralScaledAtTheMiddleGoApart()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        handles.Choose(SceneTool.Scale);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        HandlePlacement[] picked = [At(1, new Vector3(-1f, 0f, 0f), quarter), At(2, new Vector3(1f, 0f, 0f))];
        HandleFrame middle = handles.Frame(picked, 2)!.Value;
        Assert.Equal(Quaternion.Identity, middle.Rotation);

        Vector2 end = Screen(camera, Vector3.UnitX * handle);
        Assert.True(handles.Begin(HandlePart.X, end, middle, picked, camera, Size, false));
        IReadOnlyList<Placed> scaled = handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size);

        float by = scaled[1].Scale.X;
        Assert.True(by > 1.1f, $"{by}");
        Assert.Equal(by, scaled[1].Translation.X, 4);
        Assert.Equal(-by, scaled[0].Translation.X, 4);
        Assert.Equal(1f, scaled[0].Scale.X);
        Assert.Equal(by, scaled[0].Scale.Z, 4);
    }

    /// <summary>
    /// While a part is held the tool, where the handle is and how it is turned do not change, and a
    /// second press takes nothing; let go of, they do.
    /// </summary>
    [Fact]
    public void WhileAPartIsHeldTheToolStays()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        Vector2 taken = Screen(camera, Vector3.UnitX * Handle(camera) * 0.5f);

        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Assert.False(handles.Begin(HandlePart.Y, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));

        handles.Choose(SceneTool.Rotate);
        handles.TogglePivot();
        handles.ToggleSpace();
        Assert.Equal((SceneTool.Move, PivotMode.Center, PivotRotation.Local), (handles.Tool, handles.Pivot, handles.Space));
        Assert.Equal(HandlePart.None, handles.Point(AtOrigin, camera, Size, taken, false));

        handles.End();
        handles.Choose(SceneTool.Rotate);
        handles.TogglePivot();
        handles.ToggleSpace();
        Assert.Equal((SceneTool.Rotate, PivotMode.Pivot, PivotRotation.Global), (handles.Tool, handles.Pivot, handles.Space));

        Assert.False(handles.Begin(HandlePart.None, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Assert.False(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero, under: true)], camera, Size, false));

        // The middle square taken with Shift is still there, held, once Shift is let go.
        var free = new SceneHandles();
        Assert.True(free.Begin(HandlePart.Free, Screen(camera, Vector3.Zero), AtOrigin, [At(7, Vector3.Zero)], camera, Size, true));
        Assert.Contains(free.Draw(AtOrigin, camera, Size, false), stroke => stroke.Color == SceneHandles.SelectedColor && stroke.Points.Count == 5);
    }

    /// <summary>
    /// Each axis is drawn in its color; the part under the pointer lit and a pixel wider; held, that
    /// part yellow and the rest gray; an axis pointing at the camera not drawn and not taken; and a
    /// circle held, the turn so far a slice of it.
    /// </summary>
    [Fact]
    public void ThePartUnderThePointerIsLitAndThePartHeldYellow()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 onX = Screen(camera, Vector3.UnitX * handle * 0.5f);

        IReadOnlyList<HandleStroke> idle = handles.Draw(AtOrigin, camera, Size, false);
        Assert.Contains(idle, stroke => stroke.Color == SceneHandles.XColor && stroke.Width == SceneHandles.LineWidth);
        Assert.DoesNotContain(idle, stroke => stroke.Color == SceneHandles.SelectedColor);

        handles.Point(AtOrigin, camera, Size, onX, false);
        IReadOnlyList<HandleStroke> lit = handles.Draw(AtOrigin, camera, Size, false);
        Assert.Contains(lit, stroke => stroke.Color == SceneHandles.XColor with { W = 1f } && stroke.Width == SceneHandles.LineWidth + 1f);

        Assert.True(handles.Begin(HandlePart.X, onX, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        IReadOnlyList<HandleStroke> held = handles.Draw(AtOrigin, camera, Size, false);
        Assert.Contains(held, stroke => stroke.Color == SceneHandles.SelectedColor);
        Assert.Contains(held, stroke => stroke.Color == SceneHandles.DisabledColor);
        Assert.DoesNotContain(held, stroke => stroke.Color == SceneHandles.YColor);
        handles.End();

        // Straight down the Z axis, which points at the camera.
        FlyCamera ahead = Looking(new Vector3(0f, 0f, 6f), Vector3.Zero);
        float near = Handle(ahead);
        Assert.NotEqual(HandlePart.Z, handles.Point(AtOrigin, ahead, Size, Screen(ahead, new Vector3(0.02f, 0.02f, 0.5f) * near), false));
        Assert.DoesNotContain(handles.Draw(AtOrigin, ahead, Size, false), stroke => stroke.Color == SceneHandles.ZColor && stroke.Kind == StrokeKind.Line && stroke.Points.Count == 2);

        // A square held, both its axes' arrows are yellow with it.
        Vector2 inSquare = Screen(camera, new Vector3(0.125f, 0.125f, 0f) * handle);
        Assert.True(handles.Begin(HandlePart.PlaneXY, inSquare, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Assert.Equal(2, handles.Draw(AtOrigin, camera, Size, false).Count(stroke => stroke.Color == SceneHandles.SelectedColor && stroke.Kind == StrokeKind.Line && stroke.Points.Count == 2));
        handles.End();

        handles.Choose(SceneTool.Rotate);
        Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
        Assert.True(handles.Begin(HandlePart.Y, Screen(camera, front), AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        handles.DragTo(Screen(camera, front) + new Vector2(40f, 0f), camera, Size);
        Assert.Contains(handles.Draw(handles.Frame([], 0)!.Value, camera, Size, false), stroke => stroke.Kind == StrokeKind.Fan);
        handles.End();

        // An axis of the scale handle held is as long as it has scaled by.
        handles.Choose(SceneTool.Scale);
        Vector2 end = Screen(camera, Vector3.UnitX * handle);
        Assert.True(handles.Begin(HandlePart.X, end, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size);
        HandleStroke cube = Assert.Single(handles.Draw(AtOrigin, camera, Size, false), stroke => stroke.Kind == StrokeKind.Fill && stroke.Color == SceneHandles.SelectedColor);
        Vector2 middle = Screen(camera, Vector3.Zero);
        Assert.True(cube.Points.Min(point => Vector2.Distance(point, middle)) > Vector2.Distance(end, middle), "the held axis's cube is past where it was");
    }

    /// <summary>
    /// An arrow dragged toward the camera keeps the point of it taken under the pointer, as far along
    /// it in handles as it was when it was taken, though a handle is a different size in the world
    /// there: the point's offset along it, scaled by the handle's size where the pointer is over
    /// where it was taken.
    /// </summary>
    [Fact]
    public void AnArrowKeepsWhereItWasTakenUnderThePointer()
    {
        var handles = new SceneHandles();
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, Vector3.UnitZ * handle * 0.5f);

        Assert.True(handles.Begin(HandlePart.Z, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Vector2 along = Toward(camera, Vector3.UnitZ);
        Vector2 at = taken + (along * 60f);
        handles.DragTo(at, camera, Size);
        Vector3 now = handles.Frame([], 0)!.Value.Position;

        // How far along the arrow from where the handle is now the pointer is, found by halving.
        float low = 0f;
        float high = handle * 3f;
        for (int step = 0; step < 60; step++)
        {
            float middle = (low + high) / 2f;
            if (Vector2.Dot(Screen(camera, now + (Vector3.UnitZ * middle)) - at, along) < 0f)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        float there = SceneLens.Across(camera, now + (Vector3.UnitZ * low), Size, 80f);
        float taken0 = handle * 0.5f / SceneLens.Across(camera, Vector3.UnitZ * handle * 0.5f, Size, 80f);
        Assert.True(MathF.Abs((low / there) - taken0) < 0.002f, $"{low / there} of a handle along, not {taken0}");
        Assert.True(MathF.Abs(there - handle) > handle * 0.05f, "the handle is no different a size there");
    }

    /// <summary>
    /// A move is rounded to a pixel's worth in the parent's own units: under a parent twenty times as
    /// big, to a twentieth of what a pixel is in the world.
    /// </summary>
    [Fact]
    public void AMoveIsRoundedInTheParentsUnits()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        var parent = new Affine(Vector3.UnitX * 20f, Vector3.UnitY * 20f, Vector3.UnitZ * 20f, Vector3.Zero);
        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);

        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero, parent: parent)], camera, Size, false));
        Placed moved = Assert.Single(handles.DragTo(taken + (Toward(camera, Vector3.UnitX) * 37f), camera, Size));

        Vector3 now = handles.Frame([], 0)!.Value.Position;
        float pixel = SceneLens.Across(camera, now, Size, 80f) / 80f;
        Assert.Equal((float)Steps.Round(now.X / 20f, pixel / 20f), moved.Translation.X);
    }

    /// <summary>
    /// At a pivot, with the handle turned as what was picked last, each picked turns about its own
    /// axes by what the handle turned about its: two turned differently each turn about their own up.
    /// </summary>
    [Fact]
    public void EachTurnsAboutItsOwnAxesAtItsPivot()
    {
        var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Local };
        handles.Choose(SceneTool.Rotate);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        var first = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f);
        var second = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.1f);
        HandlePlacement[] picked = [At(1, Vector3.Zero, first), At(2, new Vector3(3f, 0f, 0f), second)];
        HandleFrame frame = handles.Frame(picked, 1)!.Value;
        Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;

        Assert.True(handles.Begin(HandlePart.Y, Screen(camera, front), frame, picked, camera, Size, false));
        IReadOnlyList<Placed> turned = handles.DragTo(Screen(camera, front) + new Vector2(25f, 0f), camera, Size);

        Quaternion own = Quaternion.Inverse(first) * turned[0].Rotation;
        Assert.True(MathF.Abs(own.X) < 1e-4f && MathF.Abs(own.Z) < 1e-4f && MathF.Abs(own.Y) > 1e-3f, $"{own}");
        AssertSameTurn(second * own, turned[1].Rotation);
        Assert.Equal(new Vector3(3f, 0f, 0f), turned[1].Translation);
    }

    /// <summary>
    /// Scaled at a pivot, each picked grows about where it is and does not move; with the handle
    /// turned as what was picked last, each along its own axis as the handle's: one turned a quarter
    /// has its own X scaled, not the axis of it lying along the handle's X.
    /// </summary>
    [Fact]
    public void ScaledAtAPivotEachGrowsWhereItIs()
    {
        var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Local };
        handles.Choose(SceneTool.Scale);
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        HandlePlacement[] picked = [At(1, Vector3.Zero), At(2, new Vector3(0f, 0f, 2f), quarter)];
        HandleFrame frame = handles.Frame(picked, 1)!.Value;

        Vector2 end = Screen(camera, Vector3.UnitX * handle);
        Assert.True(handles.Begin(HandlePart.X, end, frame, picked, camera, Size, false));
        IReadOnlyList<Placed> scaled = handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size);

        // The second lies along its own X from the first, which a scale about the first would move.
        Assert.Equal(new Vector3(0f, 0f, 2f), scaled[1].Translation);
        Assert.True(scaled[1].Scale.X > 1.1f, $"{scaled[1].Scale}");
        Assert.Equal((1f, 1f), (scaled[1].Scale.Y, scaled[1].Scale.Z));
        Assert.Equal(scaled[0].Scale.X, scaled[1].Scale.X);
    }

    /// <summary>
    /// An axis pointing at a camera nearer than a unit is measured along it the other way, so a drag
    /// of it still scales: the line it is measured along turned round toward the camera.
    /// </summary>
    [Fact]
    public void AnAxisTowardANearCameraStillScales()
    {
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Scale);
        FlyCamera camera = Looking(new Vector3(0.2f, 0.2f, 0.5f), Vector3.Zero);
        float handle = Handle(camera);
        Vector2 end = Screen(camera, Vector3.UnitZ * handle);

        Assert.True(handles.Begin(HandlePart.Z, end, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        Placed scaled = Assert.Single(handles.DragTo(end + (Toward(camera, Vector3.UnitZ * handle) * 20f), camera, Size));
        Assert.True(scaled.Scale.Z > 1.05f, $"{scaled.Scale}");
    }

    /// <summary>
    /// An arrow pointing away from the camera, dragged on toward where it vanishes, past the view's
    /// edge, goes on by the pointer's way along it on the screen once its ray runs nearly along the
    /// plane it is met in, rather than shooting off to where the two nearly meet.
    /// </summary>
    [Fact]
    public void AnArrowDraggedTowardWhereItVanishesDoesNotShootOff()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Looking(new Vector3(-3f, 2.5f, -6f), Vector3.Zero);
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);
        Vector2 along = Toward(camera, Vector3.UnitX);

        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, [At(7, Vector3.Zero)], camera, Size, false));
        float furthest = 0f;
        for (int step = 1; step <= 39; step++)
        {
            Placed moved = Assert.Single(handles.DragTo(taken + (along * (step * 20f)), camera, Size));
            furthest = MathF.Max(furthest, moved.Translation.X);
        }

        Assert.InRange(furthest, 50f, 1000f);
    }

    /// <summary>What the handles snap to unless a project says otherwise: a quarter of a meter, fifteen degrees and a tenth.</summary>
    private static readonly SnapSteps Snapped = SnapSteps.Default;

    /// <summary>Takes <paramref name="part"/> of a handle at what <paramref name="placed"/> is, a length of the handle from it along <paramref name="along"/>, scaled by <paramref name="by"/>.</summary>
    private static (Vector2 Taken, Vector2 Toward) TakeAlong(SceneHandles handles, HandlePart part, HandlePlacement placed, FlyCamera camera, Vector3 along, float by = 0.5f)
    {
        HandleFrame frame = handles.Frame([placed], placed.Entity)!.Value;
        float handle = SceneLens.Across(camera, frame.Position, Size, 80f);
        Vector2 taken = Screen(camera, frame.Position + (along * handle * by));
        Assert.True(handles.Begin(part, taken, frame, [placed], camera, Size, false));
        return (taken, Vector2.Normalize(Screen(camera, frame.Position + along) - Screen(camera, frame.Position)));
    }

    /// <summary>
    /// Snapped, an arrow lands what is picked on a multiple of the move step along it, at once and as
    /// it goes, the handle with it, and leaves it as it was across it; snapping let go of halfway, it
    /// goes free again.
    /// </summary>
    [Fact]
    public void ASnappedArrowLandsOnTheStep()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Aside();
        HandlePlacement cube = At(7, new Vector3(0.1f, 0.3f, -0.2f));
        (Vector2 taken, Vector2 toward) = TakeAlong(handles, HandlePart.X, cube, camera, Vector3.UnitX);

        Placed still = Assert.Single(handles.DragTo(taken, camera, Size, Snapped));
        Assert.Equal(new Vector3(0f, 0.3f, -0.2f), still.Translation);
        AssertNear(still.Translation, handles.Frame([], 0)!.Value.Position);

        float furthest = 0f;
        for (int pixels = 7; pixels <= 70; pixels += 9)
        {
            Placed moved = Assert.Single(handles.DragTo(taken + (toward * pixels), camera, Size, Snapped));
            Assert.Equal(SnapSteps.Land(moved.Translation.X, 0.25f), moved.Translation.X);
            Assert.Equal((0.3f, -0.2f), (moved.Translation.Y, moved.Translation.Z));
            AssertNear(moved.Translation, handles.Frame([], 0)!.Value.Position);
            furthest = moved.Translation.X;
        }

        Assert.True(furthest >= 0.5f, $"{furthest}");
        Placed free = Assert.Single(handles.DragTo(taken + (toward * 37f), camera, Size));
        Assert.NotEqual(SnapSteps.Land(free.Translation.X, 0.25f), free.Translation.X);
    }

    /// <summary>
    /// Snapped, a square lands what is picked on the step along both its axes, and leaves it as it
    /// was along the third; and the middle square, across the view, along all three it moves along.
    /// </summary>
    [Fact]
    public void ASnappedSquareLandsOnTheStepAlongBoth()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Aside();
        HandlePlacement cube = At(7, new Vector3(0.1f, 0.3f, -0.2f));
        (Vector2 taken, _) = TakeAlong(handles, HandlePart.PlaneXY, cube, camera, new Vector3(1f, 1f, 0f), 0.125f);

        Placed moved = Assert.Single(handles.DragTo(taken + new Vector2(45f, -35f), camera, Size, Snapped));
        Assert.Equal(SnapSteps.Land(moved.Translation.X, 0.25f), moved.Translation.X);
        Assert.Equal(SnapSteps.Land(moved.Translation.Y, 0.25f), moved.Translation.Y);
        Assert.Equal(-0.2f, moved.Translation.Z);
        Assert.NotEqual(new Vector3(0f, 0.25f, -0.2f), moved.Translation);
        handles.End();

        HandleFrame frame = handles.Frame([cube], 7)!.Value;
        Assert.True(handles.Begin(HandlePart.Free, Screen(camera, frame.Position), frame, [cube], camera, Size, true));
        Placed across = Assert.Single(handles.DragTo(Screen(camera, frame.Position) + new Vector2(25f, 15f), camera, Size, Snapped));
        Assert.Equal(across.Translation, new Vector3(SnapSteps.Land(across.Translation.X, 0.25f), SnapSteps.Land(across.Translation.Y, 0.25f), SnapSteps.Land(across.Translation.Z, 0.25f)));
    }

    /// <summary>
    /// Snapped in a 2D view, the middle square lands what is picked across the view alone: its depth,
    /// which the view looks straight along, stays as it was.
    /// </summary>
    [Fact]
    public void ASnappedMoveAcrossA2DViewKeepsItsDepth()
    {
        var handles = new SceneHandles { Space = PivotRotation.Global };
        FlyCamera camera = Looking(new Vector3(0f, 0f, 10f), Vector3.Zero);
        HandlePlacement sprite = At(7, new Vector3(0.1f, 0.3f, 0.4f));
        HandleFrame frame = handles.Frame([sprite], 7)!.Value;
        Assert.True(handles.Begin(HandlePart.Free, Screen(camera, frame.Position), frame, [sprite], camera, Size, true));

        Placed moved = Assert.Single(handles.DragTo(Screen(camera, frame.Position) + new Vector2(30f, -20f), camera, Size, Snapped));
        Assert.Equal(SnapSteps.Land(moved.Translation.X, 0.25f), moved.Translation.X);
        Assert.Equal(SnapSteps.Land(moved.Translation.Y, 0.25f), moved.Translation.Y);
        Assert.Equal(0.4f, moved.Translation.Z, 4);
    }

    /// <summary>
    /// Snapped, an arrow along none of the parent's axes - the handle turned as what is picked is -
    /// moves it by whole steps along itself, from where it was; one under a parent turned and scaled,
    /// along one of the parent's axes, lands it on a multiple of the step in the parent's own units,
    /// as the Inspector has them.
    /// </summary>
    [Fact]
    public void ASnappedMoveIsInTheParentsSpace()
    {
        var handles = new SceneHandles { Space = PivotRotation.Local, Pivot = PivotMode.Pivot };
        FlyCamera camera = Aside();
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 30f * MathF.PI / 180f);
        Vector3 along = Vector3.Transform(Vector3.UnitX, turned);
        HandlePlacement cube = At(7, new Vector3(0.1f, 0f, 0f), turned);
        (Vector2 taken, Vector2 toward) = TakeAlong(handles, HandlePart.X, cube, camera, along);

        Assert.Equal(cube.Translation, Assert.Single(handles.DragTo(taken, camera, Size, Snapped)).Translation);
        Vector3 by = Assert.Single(handles.DragTo(taken + (toward * 50f), camera, Size, Snapped)).Translation - cube.Translation;
        float steps = by.Length() / 0.25f;
        Assert.True(steps > 0.9f, $"{by}");
        Assert.Equal(MathF.Round(steps), steps, 3);
        AssertNear(along * by.Length(), by);
        handles.End();

        var global = new SceneHandles { Space = PivotRotation.Global };
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var parent = new Affine(
            Vector3.Transform(Vector3.UnitX, quarter) * 2f,
            Vector3.Transform(Vector3.UnitY, quarter) * 2f,
            Vector3.Transform(Vector3.UnitZ, quarter) * 2f,
            new Vector3(0.3f, 0f, 0f));
        HandlePlacement child = At(8, new Vector3(0.1f, 0.2f, 0.3f), parent: parent);
        (Vector2 childTaken, Vector2 childToward) = TakeAlong(global, HandlePart.X, child, camera, Vector3.UnitX);
        Placed moved = Assert.Single(global.DragTo(childTaken + (childToward * 60f), camera, Size, Snapped));
        Assert.Equal((0.1f, 0.2f), (moved.Translation.X, moved.Translation.Y));
        Assert.Equal(SnapSteps.Land(moved.Translation.Z, 0.25f), moved.Translation.Z);
        Assert.True(moved.Translation.Z >= 0.5f, $"the world's X is the parent's Z: {moved.Translation}");
        global.End();

        // Turned the other way, the world's X is the parent's -Z: moved along X, its Z goes down.
        var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f);
        var other = new Affine(Vector3.Transform(Vector3.UnitX, back), Vector3.Transform(Vector3.UnitY, back), Vector3.Transform(Vector3.UnitZ, back), Vector3.Zero);
        HandlePlacement backward = At(9, new Vector3(0.1f, 0.2f, 0.3f), parent: other);
        (Vector2 backTaken, Vector2 backToward) = TakeAlong(global, HandlePart.X, backward, camera, Vector3.UnitX);
        Placed went = Assert.Single(global.DragTo(backTaken + (backToward * 60f), camera, Size, Snapped));
        Assert.Equal(SnapSteps.Land(went.Translation.Z, 0.25f), went.Translation.Z);
        Assert.True(went.Translation.Z <= -0.25f, $"the world's X is the parent's -Z: {went.Translation}");
    }

    /// <summary>
    /// Snapped, several picked move as far as the first, which lands on the step: each keeps how far
    /// it was from it.
    /// </summary>
    [Fact]
    public void SnappedTheRestMoveAsFarAsTheFirst()
    {
        var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Global };
        FlyCamera camera = Aside();
        float handle = Handle(camera);
        Vector2 taken = Screen(camera, Vector3.UnitX * handle * 0.5f);
        HandlePlacement[] picked = [At(1, new Vector3(0.1f, 0f, 0f)), At(2, new Vector3(2.07f, 1f, 0f))];

        Assert.True(handles.Begin(HandlePart.X, taken, AtOrigin, picked, camera, Size, false));
        IReadOnlyList<Placed> moved = handles.DragTo(taken + (Toward(camera, Vector3.UnitX) * 40f), camera, Size, Snapped);
        Assert.Equal(SnapSteps.Land(moved[0].Translation.X, 0.25f), moved[0].Translation.X);
        Assert.Equal(moved[0].Translation.X + 1.97f, moved[1].Translation.X, 4);
        Assert.Equal(1f, moved[1].Translation.Y);
    }

    /// <summary>
    /// Snapped, a circle lands what is picked on a multiple of fifteen degrees about its axis, as the
    /// Inspector has the angle: one at seven degrees about the world's up, tilted or not, turned about
    /// it lands on fifteen's multiples, its tilt kept; the inside of the circles turns it free.
    /// </summary>
    [Fact]
    public void ASnappedCircleLandsTheAngleOnTheStep()
    {
        FlyCamera camera = Aside();
        foreach (float tilt in new[] { 0f, 40f })
        {
            var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Global };
            handles.Choose(SceneTool.Rotate);
            float handle = Handle(camera);
            Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
            Vector2 taken = Screen(camera, front);
            var seven = Quaternion.CreateFromYawPitchRoll(7f * MathF.PI / 180f, tilt * MathF.PI / 180f, 0f);
            HandlePlacement cube = At(7, Vector3.Zero, seven);
            Assert.True(handles.Begin(HandlePart.Y, taken, AtOrigin, [cube], camera, Size, false));

            Vector2 along = Vector2.Normalize(Screen(camera, Vector3.Transform(front, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.05f))) - taken);
            var seen = new HashSet<double>();
            for (int pixels = 0; pixels <= 60; pixels += 6)
            {
                Quaternion turned = Assert.Single(handles.DragTo(taken + (along * pixels), camera, Size, Snapped)).Rotation;
                (double x, double y, double z) = EulerAngles.FromQuaternion(turned.X, turned.Y, turned.Z, turned.W);
                double steps = y / 15d;
                Assert.True(Math.Abs(steps - Math.Round(steps)) < 1e-4, $"{y} at {tilt}");
                Assert.Equal(tilt, x, 3);
                Assert.Equal(0d, z, 3);
                seen.Add(Math.Round(y));
            }

            Assert.True(seen.Count >= 2, $"turned by steps: {string.Join(", ", seen)}");
        }

        // A step that is not a whole turn's share, its angle read the same whichever sign its
        // quaternion has; and a child under a parent lying on its back, about the parent's own axis.
        var lying = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        var parent = new Affine(Vector3.Transform(Vector3.UnitX, lying), Vector3.Transform(Vector3.UnitY, lying), Vector3.Transform(Vector3.UnitZ, lying), Vector3.Zero);
        var sevenAboutZ = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 7f * MathF.PI / 180f);
        foreach ((HandlePlacement turned, int axis, float step) in new[]
        {
            (At(7, Vector3.Zero, -Quaternion.CreateFromAxisAngle(Vector3.UnitY, 7f * MathF.PI / 180f)), 1, 25f),
            (At(8, Vector3.Zero, sevenAboutZ, parent: parent), 2, 15f),
        })
        {
            var handles = new SceneHandles { Pivot = PivotMode.Pivot, Space = PivotRotation.Global };
            handles.Choose(SceneTool.Rotate);
            float handle = Handle(camera);
            Vector3 front = Vector3.Normalize(new Vector3(3f, 0f, 6f)) * handle;
            Vector2 taken = Screen(camera, front);
            Assert.True(handles.Begin(HandlePart.Y, taken, AtOrigin, [turned], camera, Size, false));
            Vector2 along = Vector2.Normalize(Screen(camera, Vector3.Transform(front, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.05f))) - taken);
            for (int pixels = 0; pixels <= 40; pixels += 8)
            {
                Quaternion q = Assert.Single(handles.DragTo(taken + (along * pixels), camera, Size, Snapped with { Rotate = step })).Rotation;
                (double x, double y, double z) = EulerAngles.FromQuaternion(q.X, q.Y, q.Z, q.W);
                double angle = axis == 1 ? y : z;
                Assert.True(Math.Abs((angle / step) - Math.Round(angle / step)) < 1e-4, $"{angle} by {step} at {pixels}");
            }
        }
    }

    /// <summary>
    /// Snapped, an axis of the scale handle lands the scale it changes on a multiple of a tenth, the
    /// others left as they were; the cube in the middle lands the largest, the rest scaled as much, and
    /// each as large as the largest landed with it.
    /// </summary>
    [Fact]
    public void ASnappedScaleLandsOnTheStep()
    {
        var handles = new SceneHandles();
        handles.Choose(SceneTool.Scale);
        FlyCamera camera = Aside();
        HandlePlacement odd = At(7, Vector3.Zero, scale: new Vector3(1.03f, 2f, 1f));
        HandleFrame frame = handles.Frame([odd], 7)!.Value;
        float handle = SceneLens.Across(camera, frame.Position, Size, 80f);
        Vector2 end = Screen(camera, frame.Position + (Vector3.UnitX * handle));

        Assert.True(handles.Begin(HandlePart.X, end, frame, [odd], camera, Size, false));
        Assert.Equal(new Vector3(1f, 2f, 1f), Assert.Single(handles.DragTo(end, camera, Size, Snapped)).Scale);
        Placed stretched = Assert.Single(handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size, Snapped));
        Assert.Equal(SnapSteps.Land(stretched.Scale.X, 0.1f), stretched.Scale.X);
        Assert.True(stretched.Scale.X > 1.1f, $"{stretched.Scale}");
        Assert.Equal((2f, 1f), (stretched.Scale.Y, stretched.Scale.Z));
        Placed loose = Assert.Single(handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 23f), camera, Size));
        Assert.NotEqual(SnapSteps.Land(loose.Scale.X, 0.1f), loose.Scale.X);

        // Exactly the step's multiple all the way, 1.9 among them, which 1.03 scaled by 1.9 / 1.03 is not.
        var landed = new HashSet<float>();
        for (int pixels = 0; pixels <= 100; pixels++)
        {
            float x = Assert.Single(handles.DragTo(end + (Toward(camera, Vector3.UnitX) * pixels), camera, Size, Snapped)).Scale.X;
            Assert.Equal(SnapSteps.Land(x, 0.1f), x);
            landed.Add(x);
        }

        Assert.Contains(1.9f, landed);
        handles.End();

        // Another picked with it scaled as much as the first was.
        HandlePlacement plain = At(9, new Vector3(0f, 0f, 1f));
        HandlePlacement[] both = [odd, plain];
        frame = handles.Frame(both, 7)!.Value;
        handle = SceneLens.Across(camera, frame.Position, Size, 80f);
        end = Screen(camera, frame.Position + (Vector3.UnitX * handle));
        Assert.True(handles.Begin(HandlePart.X, end, frame, both, camera, Size, false));
        IReadOnlyList<Placed> together = handles.DragTo(end + (Toward(camera, Vector3.UnitX) * 30f), camera, Size, Snapped);
        Assert.Equal(SnapSteps.Land(together[0].Scale.X, 0.1f), together[0].Scale.X);
        Assert.Equal(together[0].Scale.X / 1.03f, together[1].Scale.X, 4);
        handles.End();

        HandlePlacement even = At(8, Vector3.Zero, scale: new Vector3(1.53f, 1.53f, 0.5f));
        frame = handles.Frame([even], 8)!.Value;
        Vector2 middle = Screen(camera, frame.Position);
        Assert.True(handles.Begin(HandlePart.Free, middle, frame, [even], camera, Size, false));
        Placed grown = Assert.Single(handles.DragTo(middle + new Vector2(20f, -20f), camera, Size, Snapped));
        Assert.Equal(SnapSteps.Land(grown.Scale.X, 0.1f), grown.Scale.X);
        Assert.Equal(grown.Scale.X, grown.Scale.Y);
        Assert.True(grown.Scale.X > 1.6f, $"{grown.Scale}");
        Assert.Equal(0.5f * grown.Scale.X / 1.53f, grown.Scale.Z, 4);

        // Evenly too, 1.8 among them, which 1.53 scaled by 1.8 / 1.53 is not.
        var evenly = new HashSet<float>();
        for (int pixels = 0; pixels <= 40; pixels++)
        {
            Vector3 scale = Assert.Single(handles.DragTo(middle + new Vector2(pixels, -pixels), camera, Size, Snapped)).Scale;
            Assert.Equal(SnapSteps.Land(scale.X, 0.1f), scale.X);
            Assert.Equal(scale.X, scale.Y);
            evenly.Add(scale.X);
        }

        Assert.Contains(1.8f, evenly);
    }

    /// <summary>A drag snaps with Ctrl held, or with the magnet on and Ctrl not held; to the project's steps.</summary>
    [Fact]
    public void CtrlOrTheMagnetSnaps()
    {
        var scene = new SceneViewModel();
        Assert.Null(scene.SnapsTo(ctrl: false));
        Assert.Equal(SnapSteps.Default, scene.SnapsTo(ctrl: true));

        scene.Snap = true;
        Assert.Equal(SnapSteps.Default, scene.SnapsTo(ctrl: false));
        Assert.Null(scene.SnapsTo(ctrl: true));
    }

    /// <summary>
    /// A number is rounded to as many decimals as a step has, a half away from zero, to fifteen
    /// at most; and a step of nothing leaves it as it is.
    /// </summary>
    [Fact]
    public void ANumberIsRoundedToItsStep()
    {
        Assert.Equal(1.23, Steps.Round(1.23456, 0.01));
        Assert.Equal(1.2346, Steps.Round(1.23456, 0.0001));
        Assert.Equal(1.23, Steps.Round(1.23456, 0.05));
        Assert.Equal(1.2, Steps.Round(1.23456, 0.5));
        Assert.Equal(13, Steps.Round(12.5, 1));
        Assert.Equal(-0.13, Steps.Round(-0.125, 0.01));
        Assert.Equal(120.5, Steps.Round(120.5, 0));
        Assert.Equal(Math.Round(0.1234567890123456789, 15), Steps.Round(0.1234567890123456789, 1e-20));
    }

    /// <summary>
    /// Against a world: a drag of the handle moves the cube at once, where the outline is asked next,
    /// and is one entry, named for the cube, however many frames it lasts; Ctrl+Z puts it back; and a
    /// drag taken back by Escape leaves nothing to undo.
    /// </summary>
    [Fact]
    public void ADragIsOneUndoAndEscapeLeavesNone()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Cube, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong cube = editor.Hierarchy.SelectedId;
        world.RunBevyFrame();

        FlyCamera camera = Aside();
        var overlay = new WorldOverlay(world);
        SceneHandles handles = editor.Scene.Handles;
        IReadOnlyList<HandlePlacement> placed = overlay.Placements([cube]);
        HandleFrame frame = handles.Frame(placed, cube)!.Value;
        float handle = SceneLens.Across(camera, frame.Position, Size, 80f);
        Vector2 taken = SceneLens.ToScreen(camera, frame.Position + (Vector3.UnitX * handle * 0.5f), Size)!.Value;

        int made = editor.History.Count;
        Assert.True(handles.Begin(HandlePart.X, taken, frame, placed, camera, Size, false));
        for (int step = 1; step <= 3; step++)
        {
            Assert.True(editor.SceneActions.Handled(overlay, handles.Tool, handles.Before, handles.DragTo(taken + new Vector2(step * 15f, 0f), camera, Size)));
            editor.History.Hold(1);
        }

        handles.End();
        editor.History.Hold(0);

        float moved = world.ReadTransform(cube)!.Value.TranslationX;
        Assert.True(moved > 0.1f, $"{moved}");
        Assert.Equal(moved, overlay.Placements([cube])[0].World.Translation.X, 5);
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo move Cube", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);

        // Taken back by Escape: the drag's own entry folds back to where it began, and is forgotten.
        placed = overlay.Placements([cube]);
        Assert.True(handles.Begin(HandlePart.X, taken, handles.Frame(placed, cube)!.Value, placed, camera, Size, false));
        Assert.True(editor.SceneActions.Handled(overlay, handles.Tool, handles.Before, handles.DragTo(taken + new Vector2(30f, 0f), camera, Size)));
        editor.History.Hold(1);
        Assert.True(editor.SceneActions.Handled(overlay, handles.Tool, handles.Before, handles.Before));
        handles.End();
        editor.History.Hold(0);

        Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);
        Assert.Equal(made, editor.History.Count);
        Assert.False(editor.History.CanRedo);

        // An entity that has gone is not moved, and nothing is remembered.
        CommandBuffer gone = world.CreateCommandBuffer();
        gone.Despawn(cube);
        world.Apply(gone);
        Assert.False(editor.SceneActions.Handled(overlay, SceneTool.Move, handles.Before, [new Placed(cube, Vector3.One, Quaternion.Identity, Vector3.One)]));
        Assert.False(editor.SceneActions.Handled(overlay, SceneTool.Move, [], []));
        Assert.Equal(made, editor.History.Count);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
