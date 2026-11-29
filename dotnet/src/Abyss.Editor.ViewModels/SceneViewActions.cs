using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Scene panel's clicks, drops, rectangles and handles do: picking what is under the
/// pointer, making sprites and giving materials where things are dropped, picking in a rectangle,
/// and moving, aligning and sizing what is picked with its handles.
/// </summary>
public sealed class SceneViewActions
{
    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;

    internal SceneViewActions(EditorViewModel editor, IEngineGateway engine)
    {
        _editor = editor;
        _engine = engine;
    }

    /// <summary>Picks what a click in the Scene panel found, and gives a dropped material file to what it landed on.</summary>
    internal void Land()
    {
        if (Interlocked.Exchange(ref _scenePick, null) is { } pick)
        {
            _editor.Hierarchy.PickInScene(pick.Under, pick.Add, pick.Toggle);
        }

        if (Interlocked.Exchange(ref _sceneDrop, null) is { } drop)
        {
            _editor.Assign([drop.Entity], drop.File);
        }
    }

    /// <summary>Picks what a rectangle dragged in the Scene panel saw.</summary>
    internal void LandBox()
    {
        if (Interlocked.Exchange(ref _sceneBox, null) is { } box)
        {
            _editor.Hierarchy.PickInBox(box.Before, box.Seen, box.How);
        }
    }

    /// <summary>
    /// What was under the pointer at the last click in the Scene panel, found on the engine thread and
    /// picked on the interface's; see <see cref="PickInScene"/>.
    /// </summary>
    private ScenePick? _scenePick;

    /// <summary>
    /// What a material file dropped in the Scene panel landed on, found on the engine thread and
    /// given it on the interface's; see <see cref="AssignInScene"/>.
    /// </summary>
    private SceneDrop? _sceneDrop;

    /// <summary>
    /// What was seen in a rectangle dragged out in the Scene panel when it last changed, found on the
    /// engine thread and picked on the interface's; see <see cref="PickInBox"/>.
    /// </summary>
    private SceneBox? _sceneBox;

    /// <summary>
    /// Picks what a click in the Scene panel at <paramref name="at"/> picks: what is under the
    /// pointer, found along the ray through it, and picked by
    /// <see cref="HierarchyViewModel.PickInScene"/> once <see cref="EditorViewModel.Show"/> runs next. Interface
    /// thread.
    /// </summary>
    /// <param name="at">Where the click was, from the view's top-left corner.</param>
    /// <param name="size">How big the view is, in the same units.</param>
    /// <param name="add">Whether Shift was held.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="icons">
    /// The entities whose icons are under the pointer, the nearest first: drawn over the scene, so
    /// before anything drawn in it. See <see cref="SceneGizmos.Under"/>.
    /// </param>
    public void PickInScene(
        Vector2 at,
        Vector2 size,
        bool add = false,
        bool toggle = false,
        IReadOnlyList<ulong>? icons = null)
    {
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);
        ulong[] first = icons is null ? [] : [.. icons];

        _engine.Post(world =>
        {
            ulong[] under = [.. first, .. world.CastRay(origin, direction).Select(hit => hit.Entity)];
            Volatile.Write(ref _scenePick, new ScenePick(under, add, toggle));
        });
    }

    /// <summary>
    /// Makes a sprite drawing an image file, named after it, where it was let go of over the Scene
    /// panel, as dropping the file there does: on the XY plane under the pointer in the 2D view, in
    /// front of the camera where it turns about in the 3D one (<see cref="EditorViewModel.DroppedAt"/>). One change,
    /// as one made from the 2D Object menu is. Interface thread.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="image">The image, by its path under the asset root.</param>
    public void DrawInScene(Vector2 at, Vector2 size, string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        _editor.Hierarchy.Edits.Create(NewEntity.Drawing(image, _editor.DroppedAt(at, size)), null);
    }

    /// <summary>
    /// Makes a sprite drawing a slice of an image file, named after the slice, where it was let go of
    /// over the Scene panel, as <see cref="DrawInScene(Vector2, Vector2, string)"/> does an image.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="image">The image, by its path under the asset root.</param>
    /// <param name="slice">The slice.</param>
    public void DrawInScene(Vector2 at, Vector2 size, string image, SpriteSlice slice)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        _editor.Hierarchy.Edits.Create(NewEntity.Drawing(image, slice, _editor.DroppedAt(at, size)), null);
    }

    /// <summary>
    /// Makes a sprite that plays images or slices dropped together on the Scene panel, where they
    /// were let go of, as <see cref="DrawInScene(Vector2, Vector2, string)"/> places one: the clip of
    /// them and a controller playing it made beside the first image (<see cref="SpriteAnimation"/>),
    /// and the sprite, showing the first, one change. Interface thread.
    /// </summary>
    /// <param name="at">Where they were dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="frames">What was dragged.</param>
    /// <returns>Whether the sprite was made.</returns>
    public bool AnimateInScene(Vector2 at, Vector2 size, IReadOnlyList<DraggedFrame> frames) =>
        _editor.Animate(frames, _editor.DroppedAt(at, size), null);

    /// <summary>
    /// Gives the nearest thing drawn under a point of the Scene panel a material file's material,
    /// as dropping the file there does: found by the engine, and given it - remembered, as
    /// <see cref="EditorViewModel.Assign(IReadOnlyList{ulong}, string)"/> does - once
    /// <see cref="EditorViewModel.Show"/> runs next. Nothing drawn there, nothing given. Interface
    /// thread.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="file">The material file, by its path under the asset root.</param>
    public void AssignInScene(Vector2 at, Vector2 size, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);

        _engine.Post(world =>
        {
            foreach (RayHit hit in world.CastRay(origin, direction))
            {
                if (world.MeshOf(hit.Entity) is not null)
                {
                    Volatile.Write(ref _sceneDrop, new SceneDrop(hit.Entity, file));
                    return;
                }
            }
        });
    }

    /// <summary>
    /// Selects what a rectangle dragged in the Scene panel from <paramref name="from"/> to
    /// <paramref name="to"/> selects: the engine finds what is seen in it, and
    /// <see cref="HierarchyViewModel.PickInBox"/> selects it when <see cref="EditorViewModel.Show"/> next runs. Called
    /// again whenever the rectangle changes; the last call wins. Interface thread.
    /// </summary>
    /// <param name="from">Where it was pressed, from the view's top-left corner.</param>
    /// <param name="to">Where the pointer is now, in the same units.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="how">How it combines with the selection: alone, added with Shift, removed with Ctrl.</param>
    /// <param name="before">The selection when it was pressed.</param>
    /// <param name="icons">
    /// The entities whose icons it touches; icons are drawn over the scene, so they count whatever is
    /// behind them. See <see cref="SceneGizmos.Within"/>.
    /// </param>
    public void PickInBox(
        Vector2 from,
        Vector2 to,
        Vector2 size,
        BoxPick how,
        IReadOnlyList<ulong> before,
        IReadOnlyList<ulong>? icons = null)
    {
        ArgumentNullException.ThrowIfNull(before);

        Lens lens = SceneLens.Of(_editor.Scene.Camera, size);
        ulong[] was = [.. before];
        ulong[] first = icons is null ? [] : [.. icons];

        _engine.Post(world =>
        {
            ulong[] seen = [.. first, .. world.SeenIn(lens, from, to)];
            Volatile.Write(ref _sceneBox, new SceneBox(was, seen, how));
        });
    }

    /// <summary>
    /// Puts back what was picked as a rectangle in the Scene panel was pressed: Escape during its
    /// drag. Posted after whatever the rectangle asked, so nothing it found comes after. Interface
    /// thread.
    /// </summary>
    /// <param name="before">What was picked as it was pressed.</param>
    public void CancelBox(IReadOnlyList<ulong> before)
    {
        ArgumentNullException.ThrowIfNull(before);

        ulong[] was = [.. before];
        _engine.Post(_ => Volatile.Write(ref _sceneBox, new SceneBox(was, [], BoxPick.Add)));
    }

    /// <summary>
    /// Writes the transforms a Scene panel handle is dragging to at once, and records them as one change
    /// with the rest of the drag. A handle writes while it is drawn, so the outline drawn after it shows
    /// the scene where it is. Engine thread, which the interface is drawn on.
    /// </summary>
    /// <remarks>
    /// The one change written here instead of posted through <see cref="ChangeWriter.Post"/>, so it is recorded here
    /// too: nothing changes that is not recorded. Its undo and redo are posted like any other change.
    /// </remarks>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <param name="tool">The tool that did it, which names it: <c>move</c>, <c>rotate</c> or <c>scale</c>.</param>
    /// <param name="before">Each entity's transform before the drag.</param>
    /// <param name="after">Each one's transform now.</param>
    /// <returns>False, recording nothing, when the world refused them because an entity is gone.</returns>
    public bool Handled(ISceneOverlay overlay, SceneTool tool, IReadOnlyList<Placed> before, IReadOnlyList<Placed> after)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.Count == 0)
        {
            return false;
        }

        if (_editor.AnimationWindow.PosesScene)
        {
            (before, after) = Keyed(overlay, before, after);

            // All of it keyed, so far: nothing of the scene's changes, and the clip's edit is remembered alone.
            if (!_keyedPlaced && before.SequenceEqual(after))
            {
                return true;
            }

            _keyedPlaced = true;
        }

        try
        {
            overlay.Place(after);
        }
        catch (AbyssException)
        {
            return false;
        }

        string done = tool switch
        {
            SceneTool.Move => "move",
            SceneTool.Rotate => "rotate",
            _ => "scale",
        };

        _editor.History.Record(new TransformChange(before, after, $"{done} {Named(after)}"));
        return true;
    }

    /// <summary>
    /// What the Scene panel's handles start from: each placement as the Scene view draws it, the
    /// Animation window's clip at the playhead in place of what it writes of an object's transform.
    /// </summary>
    public IReadOnlyList<HandlePlacement> AsDrawn(IReadOnlyList<HandlePlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        return !_editor.AnimationWindow.PosesScene
            ? placements
            : [.. placements.Select(each => _editor.AnimationWindow.Posed(new Placed(each.Entity, each.Translation, each.Rotation, each.Scale)) is { } posed
                ? each with { Translation = posed.Translation, Rotation = posed.Rotation, Scale = posed.Scale }
                : each)];
    }

    /// <summary>The handle drag the keys of the Animation window's clip were last given for, by the transforms it started from.</summary>
    private IReadOnlyList<Placed>? _keyedFor;

    /// <summary>The clip as it was before that drag keyed it, which Escape puts back.</summary>
    private AnimationClipDocument? _keyedFrom;

    /// <summary>The scene's own transforms as that drag found them, under the clip.</summary>
    private IReadOnlyList<Placed> _keyedOwn = [];

    /// <summary>Whether that drag has changed anything of the scene's, which Escape then puts back too.</summary>
    private bool _keyedPlaced;

    /// <summary>
    /// A handle's drag while the Animation window poses the scene, from the transforms as drawn, with
    /// what it keys taken out (<see cref="AnimationWindowViewModel.KeyTransform"/>): the scene's own
    /// transforms before, as the drag found them, and after, with what nothing keyed of it. A drag let
    /// go of with Escape, given back the transforms it started from, puts the clip and the scene back
    /// as they were.
    /// </summary>
    private (IReadOnlyList<Placed> Before, IReadOnlyList<Placed> After) Keyed(ISceneOverlay overlay, IReadOnlyList<Placed> before, IReadOnlyList<Placed> after)
    {
        if (!ReferenceEquals(before, _keyedFor))
        {
            _keyedFor = before;
            _keyedFrom = _editor.AnimationWindow.Document?.Copy();
            _keyedPlaced = false;
            _keyedOwn = [.. before.Select(each => overlay.Placements([each.Entity]) is [var own] ? new Placed(each.Entity, own.Translation, own.Rotation, own.Scale) : each)];
        }

        if (ReferenceEquals(before, after))
        {
            if (_keyedFrom is { } start)
            {
                _editor.AnimationWindow.PutBack(start);
            }

            return (_keyedOwn, _keyedOwn);
        }

        List<Placed> scene = [];
        for (int at = 0; at < after.Count; at++)
        {
            Placed own = at < _keyedOwn.Count ? _keyedOwn[at] : after[at];
            Placed from = at < before.Count ? before[at] : after[at];
            scene.Add(_editor.AnimationWindow.KeyTransform(own, from, after[at]).Scene);
        }

        return (_keyedOwn, scene);
    }

    /// <summary>What a change of the transforms of <paramref name="placed"/> calls them: the one entity's name, or how many.</summary>
    private string Named(IReadOnlyList<Placed> placed) =>
        placed.Count == 1 ? _editor.Hierarchy.LabelOf(placed[0].Entity) ?? "entity" : $"{placed.Count} entities";

    /// <summary>
    /// Why the Entity menu's Align with View and Move to View cannot move what is picked, or null when
    /// they can: nothing is picked, nothing picked has a place in the scene, or what is open on its own
    /// is a model's prefab or a UI document, whose entities are placed elsewhere.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it; null while the panel draws none.</param>
    public string? WhyNotAligned(ISceneOverlay? overlay) =>
        _editor.Hierarchy.ReadOnly ? "A model's prefab is changed in the model's import settings"
        : _editor.Stage is { IsUi: true } ? "A UI document's elements are placed by its layout"
        : WhyNotViewAligned(overlay);

    /// <summary>Why the Entity menu's Align View to Selected cannot take the Scene view to what is picked, or null when it can.</summary>
    /// <param name="overlay">The world, as the Scene panel reaches it; null while the panel draws none.</param>
    public string? WhyNotViewAligned(ISceneOverlay? overlay) =>
        _editor.Hierarchy.PickedIds.Count == 0 ? "Nothing is picked"
        : overlay is null || Movable(overlay).Length == 0 ? "Nothing picked has a place in the scene"
        : null;

    /// <summary>
    /// Puts the topmost of what is picked where the Scene panel's view looks from, turned the way it
    /// looks: Align with View, so a camera sees what the view sees. In the 2D view, which looks
    /// straight at the scene from far off, each goes to the middle of the view instead, keeping its
    /// depth and how it is turned. One change, which one Ctrl+Z puts back.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, changing nothing, where it cannot; see <see cref="WhyNotAligned"/>.</returns>
    public bool AlignWithView(ISceneOverlay overlay) =>
        Align(overlay, toMiddle: _editor.Scene.Camera.TwoD, what => $"align {what} with view");

    /// <summary>
    /// Moves the topmost of what is picked to the middle of the Scene panel's view, as far in as the
    /// point it turns round, each turned as it was: Move to View. In the 2D view each keeps its depth.
    /// One change, which one Ctrl+Z puts back.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, changing nothing, where it cannot; see <see cref="WhyNotAligned"/>.</returns>
    public bool MoveToView(ISceneOverlay overlay) =>
        Align(overlay, toMiddle: true, what => $"move {what} to view");

    /// <summary>
    /// Takes the Scene panel's view to look from where the picked entity is, the way it faces, as a
    /// camera there would: Align View to Selected. Eased there as F frames, its size kept. In the 2D
    /// view, and while the view's turning is locked, it keeps its turn and only moves there. The view
    /// is not the scene's, so nothing is remembered to undo.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, moving nothing, where it cannot; see <see cref="WhyNotViewAligned"/>.</returns>
    public bool AlignViewToSelected(ISceneOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);

        // The entity picked last, where it has a place; else the first of what does.
        IReadOnlyList<HandlePlacement> lead = _editor.Hierarchy.SelectedId != 0 ? overlay.Placements([_editor.Hierarchy.SelectedId]) : [];
        HandlePlacement[] movable = Movable(overlay);
        if (lead.Count == 0 && movable.Length == 0)
        {
            return false;
        }

        HandlePlacement from = lead.Count > 0 ? lead[0] : movable[0];
        FlyCamera camera = _editor.Scene.Camera;
        float size = camera.TargetSize;
        Vector3 at = from.World.Translation;

        if (camera.TwoD)
        {
            camera.LookAt(at with { Z = camera.TargetPivot.Z }, camera.TargetRotation, size);
            return true;
        }

        // LookAt puts the camera as far behind the pivot as its size has it see from: twice the size
        // drawn orthographic (FlyCamera.Distance).
        Quaternion turn = camera.RotationLocked ? camera.TargetRotation : SceneHandles.RotationOf(from.World);
        float distance = camera.Orthographic ? 2f * size : FlyCamera.DistanceFor(size);
        camera.LookAt(at + (Vector3.Transform(-Vector3.UnitZ, turn) * distance), turn, size);
        return true;
    }

    /// <summary>What of what is picked the Scene panel's handles would move: those with a place, each under nothing else picked.</summary>
    private HandlePlacement[] Movable(ISceneOverlay overlay) =>
        [.. overlay.Placements(_editor.Hierarchy.PickedIds).Where(each => !each.UnderPicked)];

    /// <summary>
    /// Gives the topmost of what is picked the Scene view's place: where its camera is, turned as it
    /// looks, or the middle of the view, turned as each was. Each is given it in its parent's space,
    /// so where it is in the world is the view's whatever is above it.
    /// </summary>
    private bool Align(ISceneOverlay overlay, bool toMiddle, Func<string, string> named)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (WhyNotAligned(overlay) is not null)
        {
            return false;
        }

        FlyCamera camera = _editor.Scene.Camera;
        HandlePlacement[] moved = Movable(overlay);
        var before = new Placed[moved.Length];
        var after = new Placed[moved.Length];
        for (int i = 0; i < moved.Length; i++)
        {
            HandlePlacement each = moved[i];
            Vector3 at = toMiddle ? camera.Pivot : camera.Position;
            if (camera.TwoD)
            {
                at.Z = each.World.Translation.Z;
            }

            before[i] = new Placed(each.Entity, each.Translation, each.Rotation, each.Scale);
            after[i] = before[i] with
            {
                Translation = SceneHandles.Local(each.Parent, at - each.Parent.Translation),
                Rotation = toMiddle ? each.Rotation : Quaternion.Normalize(Quaternion.Inverse(SceneHandles.RotationOf(each.Parent)) * camera.Rotation),
            };
        }

        try
        {
            overlay.Place(after);
        }
        catch (AbyssException)
        {
            return false;
        }

        _editor.History.Record(new TransformChange(before, after, named(Named(after))));
        return true;
    }

    /// <summary>
    /// Gives what the Rect tool in the Scene panel is dragging the transforms it has taken them to, as
    /// <see cref="Handled"/> does, and the sprites the size or the pivot it has given them, posted;
    /// and remembers all of it as one change with the rest of the drag.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <param name="before">What the drag started from.</param>
    /// <param name="after">What it has done.</param>
    /// <param name="done">What it does, which names it: <c>resize</c>, say; see <see cref="SceneHandles.RectDone"/>.</param>
    /// <returns>False, remembering nothing, when the world would not take them: one has gone.</returns>
    public bool Rected(ISceneOverlay overlay, RectState before, RectState after, string done)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.Placed.Count == 0)
        {
            return false;
        }

        try
        {
            overlay.Place(after.Placed);
        }
        catch (AbyssException)
        {
            return false;
        }

        string what = after.Placed.Count == 1 ? _editor.Hierarchy.LabelOf(after.Placed[0].Entity) ?? "entity" : $"{after.Placed.Count} entities";
        string name = $"{done} {what}";
        var changes = new List<Change> { new TransformChange(before.Placed, after.Placed, name) };

        foreach (RectSprite sprite in after.Sprites)
        {
            RectSprite was = before.Sprites.FirstOrDefault(each => each.Entity == sprite.Entity);
            if (was.Entity != sprite.Entity)
            {
                continue;
            }

            if (after.Sized && overlay.Choice(sprite.Entity, SpriteSizeRow.Component, SpriteSizeRow.Path) is { } size)
            {
                changes.Add(new ChoiceChange(sprite.Entity, size.Component, SpriteSizeRow.Path, SceneRect.SizeJson(was.Size), SceneRect.SizeJson(sprite.Size), name));
            }

            if (after.Pivoted
                && overlay.Field(sprite.Entity, ViewModels.SpriteEditor.PivotComponent, $"{PivotRow.Field}.x") is { } x
                && overlay.Field(sprite.Entity, ViewModels.SpriteEditor.PivotComponent, $"{PivotRow.Field}.y") is { } y)
            {
                changes.Add(new FieldsChange(
                    [x with { Value = FieldValue.Of(was.Anchor.X) }, y with { Value = FieldValue.Of(was.Anchor.Y) }],
                    [x with { Value = FieldValue.Of(sprite.Anchor.X) }, y with { Value = FieldValue.Of(sprite.Anchor.Y) }],
                    name));
            }
        }

        // The transforms are written; what else it changes is posted, as the inspector's changes are.
        foreach (Change each in changes.Skip(1))
        {
            _editor.Changes.Post(each, forward: true);
        }

        _editor.History.Record(changes.Count == 1 ? changes[0] : new ManyChange(changes, name));
        return true;
    }

    /// <summary>A click in the Scene panel, and what was under the pointer.</summary>
    /// <param name="Under">The entities under it, topmost first.</param>
    /// <param name="Add">Whether Shift was held.</param>
    /// <param name="Toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    private sealed record ScenePick(IReadOnlyList<ulong> Under, bool Add, bool Toggle);

    /// <summary>A material file dropped in the Scene panel, and what it landed on.</summary>
    /// <param name="Entity">The nearest thing drawn under where it was dropped.</param>
    /// <param name="File">The material file, by its path under the asset root.</param>
    private sealed record SceneDrop(ulong Entity, string File);

    /// <summary>A rectangle in the Scene panel, and what was seen in it.</summary>
    /// <param name="Before">What was picked as it was pressed.</param>
    /// <param name="Seen">The entities seen in it.</param>
    /// <param name="How">What it does with them.</param>
    private sealed record SceneBox(IReadOnlyList<ulong> Before, IReadOnlyList<ulong> Seen, BoxPick How);
}
