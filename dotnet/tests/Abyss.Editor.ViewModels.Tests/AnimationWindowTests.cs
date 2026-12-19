using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Animation window: the picked entity's clips followed, a clip file opened on its own, frames
/// dropped, moved, picked and taken out on whole samples, Samples and Loop and the other lanes edited,
/// each edit written and taken back; the sprite drawn at the playhead until the window lets go; and
/// Create making a clip, a controller and an Animator.
/// </summary>
public sealed class AnimationWindowTests : IDisposable
{
    private const string Coins = "sprites/coins.tga";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-animation-window-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AnimationWindowTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        SheetImage.WriteCoins(Path.Combine(Assets, "sprites", "coins.tga"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>An editor on a world of the game's and a scene, the image cut into its six coins.</summary>
    private (EditorViewModel Editor, World World, SceneId Scene) Editor()
    {
        var database = AssetDatabase.Open(Assets);
        database.Set(Coins, database.SettingsOf(Coins) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Coins, new SpriteSheet(SpriteMode.Multiple, 0, 0, []));

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.OpenSpriteEditor(Coins);
        editor.SpriteEditor.Kind = SliceKind.Automatic;
        editor.SpriteEditor.Slice();
        editor.SpriteEditor.Save();
        Show(editor);
        return (editor, world, scene);
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>An editor whose picked sprite plays a clip of the coins, the window following it.</summary>
    private (EditorViewModel Editor, World World, SceneId Scene, ulong Sprite) Animated()
    {
        (EditorViewModel editor, World world, SceneId scene) = Editor();
        Assert.True(editor.Animate([.. editor.SpriteEditor.Slices.Select(slice => new DraggedFrame(Coins, slice))], null));
        Show(editor);
        Show(editor);
        return (editor, world, scene, editor.Hierarchy.SelectedId);
    }

    private DraggedFrame Slice(EditorViewModel editor, int at) => new(Coins, editor.SpriteEditor.Slices[at]);

    /// <summary>
    /// The window follows the picked entity: its controller's clips, the clip file picked and read; a
    /// model's clip listed and not edited, the clip picked kept as the entity is followed again, and
    /// a clip file picked before a model's listed above it; nothing picked, nothing shown and why;
    /// and a clip file opened on its own kept while nothing is picked.
    /// </summary>
    [Fact]
    public void TheWindowFollowsThePickedEntitysClips()
    {
        (EditorViewModel editor, _, _, ulong sprite) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.Equal(sprite, window.Entity);
        Assert.True(window.HasAnimator);
        AnimationWindowClip clip = Assert.Single(window.Clips);
        Assert.Equal(("sprites/coins.anim", "coins", true), (clip.Path, clip.Name, clip.Editable));
        Assert.Same(clip, window.Clip);
        Assert.Equal(6, window.Frames.Count);
        Assert.Equal(0.5f, window.Timeline.Duration, 4);
        Assert.Null(window.Empty);

        // A state playing a model's clip is listed, and not edited; picked, it is kept as the entity
        // is followed again.
        string controller = Path.Combine(Assets, "sprites", "coins.controller");
        ControllerDocument document = ControllerDocument.Parse(File.ReadAllText(controller));
        // A blend space's clips are listed with the state's, and a clip two states play once.
        document.Layers[0].States.Insert(0, new ControllerState { Name = "Walk", Clip = "models/hero.glb#Walk" });
        document.Layers[0].States.Add(new ControllerState { Name = "Again", Clip = "sprites/coins.anim" });
        document.Layers[0].States.Add(new ControllerState { Name = "Moving", Blend = new BlendSpace { Points = { new BlendPoint { Clip = "models/hero.glb#Run" } } } });
        File.WriteAllText(controller, document.Text());
        File.SetLastWriteTimeUtc(controller, DateTime.UtcNow.AddSeconds(5));
        Show(editor);
        Assert.Equal(["Walk", "coins", "Run"], window.Clips.Select(listed => listed.Name));
        AnimationWindowClip walk = window.Clips[0];
        Assert.Equal(("Walk", false, "models/hero.glb"), (walk.Name, walk.Editable, walk.File));
        Assert.Equal("sprites/coins.anim", window.Clip?.Path);
        window.Pick(walk);
        Assert.Null(window.Document);
        Assert.Empty(window.Frames);
        Show(editor);
        Assert.Equal(walk.Path, window.Clip?.Path);

        // Picked afresh: the clip file, not the model's clip listed before it.
        editor.Hierarchy.Deselect();
        Show(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == sprite));
        Show(editor);
        Assert.Equal("sprites/coins.anim", window.Clip?.Path);

        // Nothing picked: nothing shown, and why.
        editor.Hierarchy.Deselect();
        Show(editor);
        Assert.Equal(0UL, window.Entity);
        Assert.Null(window.Clip);
        Assert.StartsWith("Pick an entity", window.Empty, StringComparison.Ordinal);
        Assert.NotNull(window.WhyNotCreate);

        // A clip file opened on its own, from the Project panel, and kept while nothing is picked.
        bool shown = false;
        editor.AnimationWindowShown += () => shown = true;
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        AssetEntryViewModel file = Assert.Single(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.IsAnimationClip);
        editor.Project.Activate(file);
        Assert.True(shown);
        Assert.Equal(("sprites/coins.anim", 0UL), (window.Clip?.Path, window.Entity));
        Show(editor);
        Assert.Equal("sprites/coins.anim", window.Clip?.Path);
        window.Tick(0f, shown: true);
        Assert.False(window.Previewing, "no entity to show it on");
    }

    /// <summary>
    /// Slices dropped on the Sprite lane go in a sample apart from where they were let go of, in the
    /// natural order of their names, replacing the frames there, and are picked; the clip is written,
    /// and the change taken back and done again.
    /// </summary>
    [Fact]
    public void FramesDroppedGoInASampleApartReplacingWhatIsThere()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        IReadOnlyList<SpriteSlice> slices = editor.SpriteEditor.Slices;
        int before = editor.History.Count;

        Assert.True(window.DropFrames([Slice(editor, 5), Slice(editor, 4), Slice(editor, 0)], 2.4f / 12f));
        Assert.Equal(
            [slices[0].Id, slices[1].Id, slices[0].Id, slices[4].Id, slices[5].Id, slices[5].Id],
            window.Frames.Select(frame => frame.Slice!.Value));
        Assert.Equal(Enumerable.Range(0, 6).Select(at => at / 12f), window.Frames.Select(frame => frame.Time));
        Assert.Equal(3, window.PickedCount);
        Assert.True(window.IsPicked(2) && window.IsPicked(3) && window.IsPicked(4));
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal("Undo coins frames dropped", editor.History.UndoName);
        Assert.Equal(window.Document!.Text(), File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim")));

        // Past the end: the clip longer.
        window.DropFrames([Slice(editor, 1)], 9f / 12f);
        Assert.Equal(7, window.Frames.Count);
        Assert.Equal(10f / 12f, window.Timeline.Duration, 4);

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal([slices[0].Id, slices[1].Id, slices[2].Id, slices[3].Id, slices[4].Id, slices[5].Id], window.Frames.Select(frame => frame.Slice!.Value));
        Assert.Equal(window.Document!.Text(), File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim")));
        editor.History.Redo.Execute();
        Assert.Equal(slices[0].Id, window.Frames[2].Slice);
        Assert.False(window.DropFrames([], 0f));
    }

    /// <summary>
    /// Frames are picked by a click, Ctrl adding or taking away, and by a stretch of time; moved by
    /// whole samples, none before the start, replacing what is there; and taken out.
    /// </summary>
    [Fact]
    public void FramesArePickedMovedAndTakenOut()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        IReadOnlyList<SpriteSlice> slices = editor.SpriteEditor.Slices;

        window.PickFrame(2);
        window.PickFrame(0);
        Assert.Equal((1, true), (window.PickedCount, window.IsPicked(0)));
        window.PickFrame(1, toggle: true);
        Assert.Equal(2, window.PickedCount);
        window.PickFrame(1, toggle: true);
        Assert.Equal(1, window.PickedCount);
        window.PickFrame(1, toggle: true);

        Assert.True(window.MovePicked(2));
        Assert.Equal([slices[0].Id, slices[1].Id, slices[4].Id, slices[5].Id], window.Frames.Select(frame => frame.Slice!.Value).Skip(0));
        Assert.Equal([2f / 12f, 3f / 12f, 4f / 12f, 5f / 12f], window.Frames.Select(frame => frame.Time));
        Assert.True(window.IsPicked(0) && window.IsPicked(1), "still picked where they landed");

        Assert.True(window.MovePicked(-10), "no further than the start");
        Assert.Equal([0f, 1f / 12f], window.Frames.Take(2).Select(frame => frame.Time));
        Assert.False(window.MovePicked(-1), "at the start already");
        Assert.False(window.MovePicked(0));

        window.PickBetween([AnimationWindowRead.SpriteRow(window)], 5f / 12f, 3.6f / 12f);
        Assert.Equal(2, window.PickedCount);
        window.PickBetween([AnimationWindowRead.SpriteRow(window)], 0f, 0f, add: true);
        Assert.Equal(3, window.PickedCount);
        Assert.True(window.RemovePicked());
        Assert.Equal([slices[1].Id], window.Frames.Select(frame => frame.Slice!.Value));
        Assert.Equal(0, window.PickedCount);
        Assert.False(window.RemovePicked(), "nothing picked");
        window.PickFrame(null);
        Assert.Equal(0, window.PickedCount);
    }

    /// <summary>
    /// At samples the frames are not on, what a drag shows is where letting go puts them: each on the
    /// sample it is nearest, so many on, no further back than the start; and what they replace.
    /// </summary>
    [Fact]
    public void ADragShowsWhereLettingGoPutsTheFrames()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.SetSamples(30f));
        window.PickFrame(1);

        int at = (int)MathF.Round(window.MovedTime(1, 0) * 30f);
        Assert.Equal(at / 30f, window.MovedTime(1, 0), 5);
        Assert.Equal((at + 1) / 30f, window.MovedTime(1, 1), 5);
        Assert.Equal(-at, window.MoveBy(-100));
        Assert.Equal(4, window.MoveBy(4));

        // Two picked, one landing where the other was: only a frame not picked is replaced.
        window.PickFrame(2);
        window.PickFrame(4, toggle: true);
        int apart = (int)MathF.Round(window.Frames[4].Time * 30f) - (int)MathF.Round(window.Frames[2].Time * 30f);
        Assert.Empty(window.Replaced(apart));
        window.PickFrame(1);

        int onto = (int)MathF.Round(window.Frames[2].Time * 30f) - at;
        Assert.Equal([new SheetMark(MarkKind.Frame, -1, window.Frames[2].Time)], window.Replaced(onto));
        Assert.Empty(window.Replaced(0));
        float landing = window.MovedTime(1, onto);
        Assert.True(window.MovePicked(onto));
        Assert.Equal(5, window.Frames.Count);
        Assert.Equal(landing, window.Frames[1].Time, 5);
    }

    /// <summary>
    /// Samples and Loop are edited and taken back; the ruler counts seconds and frames; the playhead
    /// steps a frame at a time, to the end, and lands on whole frames, and goes as far as the ruler
    /// shows, past the clip's end; the lanes zoom and pan.
    /// </summary>
    [Fact]
    public void SamplesLoopAndThePlayhead()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;

        Assert.Equal("1:06", window.Stamp(1.5f));
        Assert.Equal("0:00", window.Stamp(0f));
        window.StepFrame(2);
        Assert.Equal(2, window.FrameNumber);
        window.StepFrame(-5);
        Assert.Equal(0, window.FrameNumber);
        window.ToEnd();
        Assert.Equal(5, window.FrameNumber);
        window.SeekFrame(2.4f / 12f);
        Assert.Equal(2f / 12f, window.Timeline.Time, 5);

        Assert.True(window.SetSamples(24f));
        Assert.Equal(24f, window.Samples);
        Assert.Equal("0:12", window.Stamp(0.5f));
        Assert.Equal(5f / 12f + (1f / 24f), window.Timeline.Duration, 4);
        Assert.False(window.SetSamples(0f));
        Assert.False(window.SetSamples(24f), "as it is");
        Assert.True(window.Loop);
        Assert.True(window.SetLoop(false));
        Assert.False(AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim"))).Loop);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal((12f, true), (window.Samples, window.Loop));

        // A second shown at least, and the playhead as far as it shows, past the last frame, where a
        // key makes the clip longer.
        window.Fit();
        Assert.Equal((0f, 1.05f), (window.ViewStart, window.ViewLength));
        window.SeekFrame(0.8f);
        Assert.Equal(10, window.FrameNumber);
        window.SeekFrame(5f);
        Assert.Equal(12, window.FrameNumber);
        window.Zoom(0.25f, 2f);
        Assert.Equal(0.525f, window.ViewLength, 4);
        Assert.Equal(0.25f - (0.25f * 0.5f), window.ViewStart, 4);
        window.Pan(-10f);
        Assert.Equal(0f, window.ViewStart);
        window.Pan(0.1f);
        Assert.Equal(0.1f, window.ViewStart, 5);

        window.Timeline.ToStart();
        window.Timeline.TogglePlay();
        window.Tick(0.3f, shown: false);
        Assert.Equal(0.3f, window.Timeline.Time, 4);
        window.Tick(0.3f, shown: false);
        Assert.Equal(0.1f, window.Timeline.Time, 4);
    }

    /// <summary>
    /// The dopesheet picks on every row: a diamond of every key picks all at its time, Ctrl takes one
    /// out, a stretch across rows picks what it covers, a row's name everything on it; one key, event
    /// or marker picked alone is what is shown under the rows, and one the lanes put on is picked.
    /// What is picked moves, is copied and pasted at the playhead, keyed, and taken out, each a step
    /// undone; a row's value at the playhead is keyed; the playhead steps from key to key; a row is
    /// folded, and taken off.
    /// </summary>
    [Fact]
    public void TheDopesheetPicksMovesCopiesAndKeysOnEveryRow()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.HasSprite);
        Assert.True(window.ShowsSprite);
        Assert.Equal(new HashSet<string> { string.Empty }, window.PathsMoved);

        // A curve put on at the start is picked; its value keyed two frames in, and read between.
        window.Lanes.AddCurve("Footing.Plant");
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 0f)], window.Marks);
        window.SeekFrame(2f / 12f);
        Assert.True(window.SetValues([(0, 3f)]));
        Assert.False(window.SetValues([(1, 3f)]), "no such curve");
        Assert.False(window.SetValues([(0, float.NaN)]));
        Assert.False(window.SetValues([]));
        window.SeekFrame(1f / 12f);
        Assert.Equal(1.5f, window.ValueOf(0), 4);
        Assert.Equal(0f, window.ValueOf(4));

        IReadOnlyList<SheetRow> rows = window.Rows;
        Assert.Equal(["summary", "sprite-lane", "events-lane", "markers-lane", "el:", "curve:0"], rows.Select(row => row.Key));
        (SheetRow summary, SheetRow sprite, SheetRow plant) = (rows[0], rows[1], rows[5]);

        // A row's diamonds, kept while the clip is as it is, and gathered again once an edit changes it.
        IReadOnlyList<SheetDiamond> diamonds = window.DiamondsOf(plant);
        Assert.Same(diamonds, window.DiamondsOf(window.Rows[5]));
        Assert.Equal([0f, 2f / 12f], diamonds.Select(diamond => diamond.Time));
        window.SeekFrame(1f / 12f);
        Assert.True(window.SetValues([(0, 1.5f)]));
        Assert.Equal([0f, 1f / 12f, 2f / 12f], window.DiamondsOf(plant).Select(diamond => diamond.Time));
        editor.History.Undo.Execute();
        Assert.Equal(diamonds, window.DiamondsOf(plant));

        // Every key's diamond at the start: the first frame and the curve's first key, which is
        // nothing alone to show under the rows; Ctrl takes the frame out, leaving the key, which is.
        window.PickMarks(window.At(summary, 0f));
        Assert.Equal(2, window.Marks.Count);
        Assert.True(window.IsPicked(summary, 0f) && window.IsPicked(0) && !window.IsPicked(1));
        Assert.False(window.IsPicked(summary, 1f / 12f));
        Assert.Null(window.Timeline.PickedCurve);
        window.PickMarks(window.At(sprite, 0f), toggle: true);
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 0f)], window.Marks);
        Assert.False(window.IsPicked(summary, 0f), "a part of what is there");
        Assert.Equal((0, 0), (window.Timeline.PickedCurve, window.Timeline.PickedKey));
        window.PickMarks(window.At(sprite, 0f), toggle: true);
        Assert.Equal(2, window.Marks.Count);
        window.PickMarks(window.At(plant, 2f / 12f), add: true);
        Assert.Equal(3, window.Marks.Count);

        // Its name: everything on it, and the row picked, which K keys.
        window.PickRow(plant);
        Assert.True(window.IsPicked(plant));
        Assert.False(window.IsPicked(sprite));
        Assert.Equal((0, (int?)null), (window.Timeline.PickedCurve, window.Timeline.PickedKey));
        window.PickRow(sprite, toggle: true);
        Assert.Equal(8, window.Marks.Count);
        window.PickRow(sprite, toggle: true);
        Assert.Equal(2, window.Marks.Count);
        Assert.False(window.IsPicked(sprite));

        // A stretch over the curve's row and the sprite's, moved two frames on: the frames replace
        // two there, the key moves; picked where they land, and undone in one step.
        window.PickBetween([sprite, plant], 1f / 12f, 2f / 12f);
        Assert.Equal(3, window.Marks.Count);
        Assert.False(window.IsPicked(plant), "the row's name let go of");
        Assert.Equal(new HashSet<SheetMark> { new(MarkKind.Frame, -1, 3f / 12f), new(MarkKind.Frame, -1, 4f / 12f) }, window.Replaced(2));
        Assert.Equal(2, window.MoveBy(2));
        Assert.Equal(-1, window.MoveBy(-5));
        int steps = editor.History.Count;
        Assert.True(window.MovePicked(2));
        Assert.Equal([0f, 3f / 12f, 4f / 12f, 5f / 12f], window.Frames.Select(frame => frame.Time));
        Assert.Equal([new CurveKey(0f, 0f), new CurveKey(4f / 12f, 3f)], window.Document!.Curves[0].Keys);
        Assert.Equal(3, window.Marks.Count);
        Assert.True(window.IsPicked(1) && window.IsPicked(2));
        Assert.Equal(steps + 1, editor.History.Count);
        Assert.Equal("Undo coins keys moved", editor.History.UndoName);
        Assert.False(window.MovePicked(0));
        editor.History.Undo.Execute();
        Assert.Equal(6, window.Frames.Count);
        Assert.Equal(2, window.Marks.Count);
        editor.History.Redo.Execute();

        // The key copied and pasted at the playhead, and copied along with Alt; then taken out.
        window.PickMarks(window.At(plant, 4f / 12f));
        Assert.False(window.CanPaste);
        Assert.True(window.CopyPicked());
        Assert.True(window.CanPaste);
        window.SeekFrame(5f / 12f);
        Assert.True(window.Paste());
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 5f / 12f)], window.Marks);
        Assert.True(window.MovePicked(1, copy: true));
        Assert.Equal([0f, 4f / 12f, 5f / 12f, 6f / 12f], window.Document!.Curves[0].Keys.Select(key => key.Time));
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 6f / 12f)], window.Marks);
        Assert.True(window.RemovePicked());
        Assert.Equal("Undo coins key removed", editor.History.UndoName);
        Assert.Empty(window.Marks);
        Assert.False(window.RemovePicked(), "nothing picked");
        Assert.False(window.CopyPicked(), "nothing picked");

        // K: the row picked keyed at the playhead at the value there, and no other; with none, every curve.
        // Lift is listed before Plant, by name, and its curve is put there: the picked curve is Lift.
        window.Lanes.AddCurve("Footing.Lift");
        int Of(string field) => window.Document!.Curves.FindIndex(curve => curve.Field == field);
        Assert.Equal((0, 1), (Of("Footing.Lift"), Of("Footing.Plant")));
        Assert.Equal(Of("Footing.Lift"), window.Timeline.PickedCurve);
        plant = window.Rows.Single(row => row.Label == "Footing.Plant");
        ClipCurve Curve(string field) => window.Document!.Curves[Of(field)];
        window.PickRow(plant);
        window.SeekFrame(2f / 12f);
        Assert.True(window.KeyPicked());
        Assert.Equal(1.5f, Curve("Footing.Plant").Keys[1].Value, 4);
        Assert.Equal([new SheetMark(MarkKind.Key, Of("Footing.Plant"), 2f / 12f)], window.Marks);
        Assert.Single(Curve("Footing.Lift").Keys);
        window.PickNone();
        Assert.Empty(window.Marks);
        window.SeekFrame(1f / 12f);
        Assert.True(window.KeyPicked());
        Assert.Equal(5, Curve("Footing.Plant").Keys.Count);
        Assert.Equal(2, Curve("Footing.Lift").Keys.Count);
        Assert.True(window.KeyRow(plant, 3f / 12f));
        Assert.Equal(6, Curve("Footing.Plant").Keys.Count);
        Assert.False(window.KeyRow(sprite, 1f / 12f), "no curve on it");

        // The playhead from key to key, a frame or a key of any row; F shows what is picked.
        window.SeekFrame(1f / 12f);
        window.StepKey(1);
        Assert.Equal(2f / 12f, window.Timeline.Time, 4);
        window.StepKey(-1);
        Assert.Equal(1f / 12f, window.Timeline.Time, 4);
        window.SeekFrame(0f);
        window.StepKey(-1);
        Assert.Equal(0f, window.Timeline.Time);
        window.PickMarks(window.At(plant, 4f / 12f).Concat(window.At(plant, 5f / 12f)));
        window.FitPicked();
        Assert.Equal((3.6f / 12f, 4.8f / 12f), (window.ViewStart, window.ViewLength), new Near());
        window.PickNone();
        window.FitPicked();
        Assert.Equal(0f, window.ViewStart);

        // An event put on is picked; picked alone it is the one shown under the rows.
        window.SeekFrame(1f / 12f);
        window.Lanes.AddEvent("Footstep");
        Assert.Equal([new SheetMark(MarkKind.Event, -1, 1f / 12f)], window.Marks);
        window.PickNone();
        Assert.Null(window.Timeline.PickedEvent);
        window.PickMarks(window.At(window.Rows[2], 1f / 12f));
        Assert.Equal(0, window.Timeline.PickedEvent);

        // The Animator's own row folded away, and back; the curve taken off from its row.
        SheetRow element = window.Rows[4];
        window.Fold(element);
        Assert.DoesNotContain(window.Rows, row => row.Key == "curve:0");
        Assert.True(window.Rows[4].Folded);
        window.Fold(element);
        Assert.Contains(window.Rows, row => row.Key == "curve:0");
        Assert.False(window.RemoveRow(sprite));
        Assert.False(window.RemoveRow(window.Rows[0]), "every key is no property");
        Assert.True(window.RemoveRow(window.Rows.Single(row => row.Label == "Footing.Plant")));
        Assert.Equal("Footing.Lift", Assert.Single(window.Document!.Curves).Field);
        Assert.Equal("Undo coins Footing.Plant removed", editor.History.UndoName);
    }

    /// <summary>
    /// The Curves view draws the curves of the rows picked by name, or every one, between the lowest
    /// and highest they reach and a tenth more, or as zoomed and panned until fitted again; what is
    /// picked moves up and down as well as along, is previewed so without being changed, and goes on
    /// as it is told - a step of Ctrl+Z each; a curve is keyed where it is double-clicked.
    /// </summary>
    [Fact]
    public void TheCurvesViewDrawsThePickedRowsCurvesOnAValueAxis()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        window.Lanes.AddCurve("Footing.Plant");
        window.Lanes.AddCurve("Footing.Lift");
        window.SeekFrame(2f / 12f);
        Assert.True(window.SetValues([(0, 3f), (1, -1f)]));
        window.PickNone();

        Assert.False(window.ShowsCurves);
        window.ShowCurves(true);
        Assert.True(window.ShowsCurves);
        Assert.Equal([0, 1], window.CurvesShown);
        Assert.Equal((-1.4f, 3.4f), window.Values, new Near());
        SheetRow plant = window.Rows.Single(row => row.Key == "curve:0");
        window.PickRow(plant);
        Assert.Equal([0], window.CurvesShown);
        Assert.Equal((-0.3f, 3.3f), window.Values, new Near());
        window.PickMarks([new SheetMark(MarkKind.Key, 0, 0f)], keepRows: true);
        window.PickMarks([], keepRows: true);
        Assert.Equal([0], window.CurvesShown);
        Assert.True(window.IsPicked(plant), "picked as the Curves view picks, the row stays picked");
        window.PickMarks([new SheetMark(MarkKind.Key, 0, 0f)]);
        Assert.Equal([0, 1], window.CurvesShown);
        window.PickRow(plant);

        window.ZoomValues(0f, 2f);
        Assert.Equal((-0.15f, 1.65f), window.ValueView!.Value, new Near());
        window.ZoomValues(float.NaN, 2f);
        window.ZoomValues(0f, 0f);
        Assert.Equal((-0.15f, 1.65f), window.Values, new Near());
        window.PanValues(1f);
        Assert.Equal((0.85f, 2.65f), window.Values, new Near());
        window.PanValues(float.PositiveInfinity);
        Assert.Equal((0.85f, 2.65f), window.Values, new Near());
        window.FitValues();
        Assert.Null(window.ValueView);
        window.PanValues(1f);
        window.ShowCurves(false);
        Assert.Null(window.ValueView);
        window.ShowCurves(true);

        // The plant's second key moved a frame on and two higher: previewed first, then moved.
        var second = new SheetMark(MarkKind.Key, 0, 2f / 12f);
        window.PickMarks([second]);
        AnimationClipDocument previewed = Assert.IsType<AnimationClipDocument>(window.Previewed(1, 2f));
        Assert.Equal(new CurveKey(3f / 12f, 5f), previewed.Curves[0].Keys[1]);
        Assert.Equal(new CurveKey(2f / 12f, 3f), window.Document!.Curves[0].Keys[1]);
        Assert.False(window.MovePicked(1, value: float.NaN));
        Assert.True(window.MovePicked(1, value: 2f));
        Assert.Equal(new CurveKey(3f / 12f, 5f), window.Document!.Curves[0].Keys[1]);
        Assert.True(window.MovePicked(0, value: -1f), "up and down alone");
        Assert.Equal(new CurveKey(3f / 12f, 4f), window.Document!.Curves[0].Keys[1]);

        // Held where it is, and said so; the two keys go on unalike.
        var moved = new SheetMark(MarkKind.Key, 0, 3f / 12f);
        Assert.Equal(KeyEase.Linear, window.PickedEase);
        Assert.True(window.SetEase(KeyEase.Constant));
        Assert.Equal("Undo coins keys constant", editor.History.UndoName);
        Assert.Equal((KeyEase.Constant, KeyEase.Constant), (window.PickedEase, window.EaseOf(moved)));
        Assert.Equal([moved], window.Marks);
        window.PickMarks([new SheetMark(MarkKind.Key, 0, 0f), moved]);
        Assert.Null(window.PickedEase);
        window.PickNone();
        Assert.False(window.SetEase(KeyEase.Smooth), "no key picked");
        Assert.Null(window.PickedEase);
        editor.History.Undo.Execute();
        Assert.Equal(KeyEase.Linear, window.EaseOf(moved));

        // Its slopes made flat, then a handle dragged: each a step of Ctrl+Z, previewed first, what
        // is picked kept.
        window.PickMarks([moved]);
        Assert.Equal(KeyTangent.Auto, window.PickedTangent);
        Assert.True(window.SetTangent(KeyTangent.Flat));
        Assert.Equal("Undo coins slopes flat", editor.History.UndoName);
        Assert.Equal(KeyTangent.Flat, window.PickedTangent);
        Assert.Equal(1.5f, Assert.IsType<AnimationClipDocument>(window.PreviewedSlope(moved, false, 1.5f)).Curves[0].Keys[1].Out);
        Assert.Equal(0f, window.Document!.Curves[0].Keys[1].Out);
        Assert.False(window.SetSlope(moved, false, float.PositiveInfinity));
        Assert.True(window.SetSlope(moved, false, 1.5f));
        Assert.Equal("Undo coins slope set", editor.History.UndoName);
        Assert.Equal(KeyTangent.Free, window.PickedTangent);
        Assert.Equal([moved], window.Marks);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(KeyTangent.Auto, window.PickedTangent);
        window.PickNone();
        Assert.False(window.SetTangent(KeyTangent.Flat), "no key picked");

        // A curve keyed where it is double-clicked; F fits the values again.
        Assert.True(window.KeyCurve(1, 1f / 12f));
        Assert.Equal(3, window.Document!.Curves[1].Keys.Count);
        window.PanValues(1f);
        window.FitPicked();
        Assert.Null(window.ValueView);
        window.PickNone();
        window.PanValues(1f);
        window.FitPicked();
        Assert.Null(window.ValueView);
    }

    /// <summary>Two times within a ten-thousandth of a second of each other.</summary>
    private sealed class Near : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) x, (float, float) y) => MathF.Abs(x.Item1 - y.Item1) < 1e-4f && MathF.Abs(x.Item2 - y.Item2) < 1e-4f;

        public int GetHashCode((float, float) obj) => 0;
    }

    /// <summary>The Events, Sync and Curve lanes edit the clip file's own, written and taken back as the frames are.</summary>
    [Fact]
    public void TheLanesEditTheClipFilesEventsMarkersAndCurves()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        string clip = window.Clip!.Name;
        window.SeekFrame(2f / 12f);

        window.Lanes.AddEvent("Footstep");
        window.Lanes.AddMarker("Down");
        window.Lanes.AddCurve("Footing.Plant");
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim")));
        Assert.Equal(("Footstep", 2f / 12f), (Assert.Single(written.Events).Type, written.Events[0].Time));
        Assert.Equal("Down", Assert.Single(written.Markers).Name);
        Assert.Equal("Footing.Plant", Assert.Single(written.Curves).Field);
        Assert.Single(window.Lanes.EventsOf(clip));
        Assert.Equal(["Down"], window.Lanes.MarkerNames());
        Assert.NotNull(window.PickedCurveOrNull());

        window.Lanes.MoveEvent(0, 4f / 12f);
        Assert.Equal(4f / 12f, window.Lanes.EventsOf(clip)[0].Time, 5);
        window.Timeline.PickEvent(0);
        window.PickFrame(1);
        Assert.Null(window.Timeline.PickedEvent);
        window.Timeline.PickEvent(0);
        Assert.Equal(0, window.PickedCount);
        window.Lanes.RenameMarker(0, "Up");
        Assert.Equal("Up", window.Lanes.MarkersOf(clip)[0].Name);
        window.Lanes.RemoveEvent(0);
        window.Lanes.RemoveMarker(0);
        window.Lanes.RemoveCurve(0);
        Assert.Empty(window.Lanes.EventsOf(clip));
        Assert.Equal("Undo coins timeline", editor.History.UndoName);
        editor.History.Undo.Execute();
        Assert.Single(window.Lanes.CurvesOf(clip));
    }

    /// <summary>
    /// The Sprite lane's pictures: the frame shown at a time, the first before it starts; what of its
    /// image each shows, its slice's rectangle; and each image once.
    /// </summary>
    [Fact]
    public void TheSpriteLaneShowsEachFramesPicture()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        IReadOnlyList<ClipFrame> frames = window.Frames;

        Assert.Equal(frames[2], window.FrameAt(2.5f / 12f));
        Assert.Equal(frames[0], window.FrameAt(0f));
        Assert.Equal(frames[0], window.FrameAt(-1f));
        Assert.Equal(frames[5], window.FrameAt(10f));

        SourcePicture picture = Assert.IsType<SourcePicture>(window.PictureOf(Coins));
        Assert.Same(picture, window.PictureOf(Coins));
        SpriteSlice last = editor.SpriteEditor.Slices[5];
        float width = picture.SourceWidth;
        float height = picture.SourceHeight;
        Assert.Equal((last.X / width, last.Y / height, (last.X + last.Width) / width, (last.Y + last.Height) / height), window.PartOf(frames[5]));
        Assert.Equal([Coins], window.Images);
    }

    /// <summary>
    /// A clip file or controller written by something else is shown as it is at once, whatever the
    /// file's time says: the clip read again, and the clips listed again.
    /// </summary>
    [Fact]
    public void AClipOrControllerWrittenElsewhereIsShownAsItIs()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        string clip = Path.Combine(Assets, "sprites", "coins.anim");
        string controller = Path.Combine(Assets, "sprites", "coins.controller");

        window.PickFrame(5);
        Assert.Equal(6, window.DiamondsOf(window.Rows[1]).Count);
        DateTime written = File.GetLastWriteTimeUtc(clip);
        AnimationClipDocument document = AnimationClipDocument.Parse(File.ReadAllText(clip));
        document.Samples = 6f;
        document.Frames.RemoveRange(3, 3);
        File.WriteAllText(clip, document.Text());
        File.SetLastWriteTimeUtc(clip, written);
        editor.AnimationClipSaved("sprites/coins.anim");
        Assert.Equal((6f, 3), (window.Samples, window.Frames.Count));
        Assert.Equal([0, 1], window.DiamondsOf(window.Rows[1]).Select(diamond => diamond.Sample));
        Assert.Equal(0, window.PickedCount);

        written = File.GetLastWriteTimeUtc(controller);
        ControllerDocument states = ControllerDocument.Parse(File.ReadAllText(controller));
        states.Layers[0].States.Add(new ControllerState { Name = "Walk", Clip = "models/hero.glb#Walk" });
        File.WriteAllText(controller, states.Text());
        File.SetLastWriteTimeUtc(controller, written);
        editor.ControllerSaved("sprites/coins.controller");
        Assert.Equal(2, window.Clips.Count);
        Assert.False(window.Saved("sprites/other.anim"), "neither");

        // The clip moved, with what the database keeps of it: found where it is now by its identity.
        File.Move(clip, Path.Combine(Assets, "sprites", "spin.anim"));
        File.Move(clip + ".abyss", Path.Combine(Assets, "sprites", "spin.anim.abyss"));
        editor.Project.Database.Refresh();
        editor.ControllerSaved("sprites/coins.controller");
        Assert.Equal("sprites/spin.anim", window.Clips[0].Path);

        // The Animator panel's edit to the controller: the clips listed again at once.
        Assert.True(editor.Animator.RemoveState(0));
        Assert.Equal(["Walk"], window.Clips.Select(listed => listed.Name));
    }

    /// <summary>
    /// The picked sprite is drawn at the playhead's frame while the window is shown, and left as it was:
    /// what a scene keeps of it does not change. The window letting go - shown no more, or another
    /// entity picked - takes the preview away.
    /// </summary>
    [Fact]
    public void TheSpriteFollowsThePlayheadUntilTheWindowLetsGo()
    {
        (EditorViewModel editor, World world, SceneId scene, ulong sprite) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        string saved = SceneFile.Capture(world, scene).Document.Entities[0].Components.Single(component => component.Name == "Sprite").Fields.Single(field => field.Name == "image").Choice!;

        window.SeekFrame(3f / 12f);
        window.Tick(0f, shown: true);
        Assert.True(window.Previewing);
        Assert.Equal(saved, SceneFile.Capture(world, scene).Document.Entities[0].Components.Single(component => component.Name == "Sprite").Fields.Single(field => field.Name == "image").Choice);
        Assert.Single(SceneFile.Capture(world, scene).Document.Entities);

        window.Tick(0f, shown: false);
        Assert.False(window.Previewing);
        Assert.False(world.EndSpritePreview(sprite), "taken away already");

        // Drawn by a stand-in in the world, which the window's letting go takes away.
        window.Tick(0f, shown: true);
        Assert.True(world.EndSpritePreview(sprite));
        window.Tick(0f, shown: false);

        window.Tick(0f, shown: true);
        Assert.True(window.Previewing);
        editor.Hierarchy.Deselect();
        Show(editor);
        Assert.False(window.Previewing);
        Assert.False(world.EndSpritePreview(sprite));
    }

    /// <summary>
    /// The picked object is drawn as the clip has it at the playhead while the window is shown - moved
    /// along X, turned about Z by its angle - and where it is once the window lets go; what the scene
    /// keeps of it never moves.
    /// </summary>
    [Fact]
    public void TheObjectFollowsThePlayheadInTheSceneUntilTheWindowLetsGo()
    {
        (EditorViewModel editor, World world, SceneId scene, ulong sprite) = Animated();
        world.GameMode = GameMode.Editing;
        AnimationWindowViewModel window = editor.AnimationWindow;
        string clip = Path.Combine(Assets, "sprites", "coins.anim");
        AnimationClipDocument document = AnimationClipDocument.Parse(File.ReadAllText(clip));
        document.Curves.Add(new ClipCurve("Transform.translation.x", false, [new CurveKey(0f, 0f), new CurveKey(0.5f, 4f)]));
        document.Curves.Add(new ClipCurve("Transform.rotation.z", false, [new CurveKey(0f, 0f), new CurveKey(0.5f, 90f)]));
        File.WriteAllText(clip, document.Text());
        editor.AnimationClipSaved("sprites/coins.anim");

        window.SeekFrame(3f / 12f);
        window.Tick(0f, shown: true);
        world.RunBevyFrame();
        GlobalTransform drawn = Drawn(world, sprite);
        Assert.Equal(2f, drawn.TranslationX, 4);
        Assert.Equal(MathF.Sqrt(0.5f), System.Runtime.Intrinsics.Vector128.GetElement(drawn.AxisX, 0), 4);

        window.Tick(0f, shown: false);
        world.RunBevyFrame();
        Assert.Equal(0f, Drawn(world, sprite).TranslationX);
        Assert.Equal(1f, System.Runtime.Intrinsics.Vector128.GetElement(Drawn(world, sprite).AxisX, 0), 5);
        Transform kept = Read<Transform>(world, sprite, world.Transform().Id);
        Assert.Equal((0f, 0f), (kept.TranslationX, kept.RotationZ));
        Assert.Single(SceneFile.Capture(world, scene).Document.Entities);
    }

    /// <summary>
    /// For a scene's object, Add Property lists its place, its turn - about Z alone, for a sprite - its
    /// size and its color; each added is keyed at the playhead with what it is now, its turn by its
    /// angle in degrees, the Inspector's; a value added again keeps its curves; and the dopesheet's
    /// rows are each property under the object, its parts under it.
    /// </summary>
    [Fact]
    public void AScenesObjectsValuesAreAddedKeyedAsTheyAre()
    {
        (EditorViewModel editor, World world, _, ulong sprite) = Animated();
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.False(window.IsElement);
        UiAnimated self = Assert.Single(window.Animated);
        Assert.Equal(string.Empty, self.Path);
        IReadOnlyList<UiProperty> properties = window.PropertiesOf(self);
        Assert.Equal(["Position", "Rotation", "Scale", "Color"], properties.Select(property => property.Name));
        Assert.Equal(["Transform.rotation.z"], properties[1].Fields);

        // Moved 3 along X and turned 30 about Z.
        Transform placed = Transform.Identity with { TranslationX = 3f };
        (placed.RotationZ, placed.RotationW) = (MathF.Sin(MathF.PI / 12f), MathF.Cos(MathF.PI / 12f));
        world.WriteTransform(sprite, placed);

        window.SeekFrame(2f / 12f);
        window.AddProperty(self, properties[1]);
        window.AddProperty(self, properties[0]);
        AnimationClipDocument document = window.Document!;
        ClipCurve turn = document.Curves.Single(curve => curve.Field == "Transform.rotation.z");
        Assert.Equal((2f / 12f, 30f), (turn.Keys[0].Time, MathF.Round(turn.Keys[0].Value, 3)));
        Assert.Equal(3f, document.Curves.Single(curve => curve.Field == "Transform.translation.x").Keys[0].Value);
        Assert.Equal(4, document.Curves.Count);

        window.AddProperty(self, properties[1]);
        Assert.Equal(4, window.Document!.Curves.Count);

        SheetRow position = window.Rows.Single(row => row.Kind == SheetRowKind.Property && row.Label == "Position");
        Assert.Equal(3, position.Curves.Count);
        Assert.Contains(window.Rows, row => row.Kind == SheetRowKind.Property && row.Label == "Rotation z");
        Assert.Null(window.RotationOf(window.Rows.Single(row => row.Label == "Rotation z")));
    }

    /// <summary>
    /// A 3D object's turn keyed as its angles is made quaternions from its Rotation row: one track of
    /// orientations, an angle no curve keyed the object's own; the angles under it are the rotation at
    /// the playhead, and one typed keys the rotation there; made Euler angles again, it is three
    /// curves keyed where the orientations were. Each is a step of Ctrl+Z.
    /// </summary>
    [Fact]
    public void AnObjectsTurnIsKeyedAsAnglesOrAsQuaternions()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        Show(editor);
        Show(editor);
        ulong box = editor.Hierarchy.SelectedId;
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        UiAnimated self = Assert.Single(window.Animated);
        Assert.Equal(SceneAnimation.Rotation, window.PropertiesOf(self).Single(property => property.Name == "Rotation"));

        // Turned 30 about Y, and keyed about Z alone: 0, then 90 held.
        Transform placed = Transform.Identity;
        (placed.RotationY, placed.RotationW) = (MathF.Sin(MathF.PI / 12f), MathF.Cos(MathF.PI / 12f));
        world.WriteTransform(box, placed);
        string file = Path.Combine(Assets, window.Clip!.Path);
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(file));
        written.Curves.Add(new ClipCurve("Transform.rotation.z", false, [new CurveKey(0f, 0f), new CurveKey(0.5f, 90f) { Ease = KeyEase.Constant }]));
        File.WriteAllText(file, written.Text());
        editor.AnimationClipSaved(window.Clip.Path);

        SheetRow angle = window.Rows.Single(row => row.Label == "Rotation z");
        Assert.Equal(RotationKeying.EulerAngles, window.RotationOf(angle));
        Assert.Null(window.RotationOf(window.Rows.Single(row => row.Kind == SheetRowKind.Element)));
        window.KeyRotationAs(angle, RotationKeying.Quaternion);
        AnimationClipDocument document = window.Document!;
        Assert.Empty(document.Curves);
        ClipOrientation track = Assert.Single(document.Orientations);
        Assert.Equal([0f, 0.5f], track.Keys.Select(key => key.Time));
        Assert.Equal(KeyEase.Constant, track.Keys[1].Ease);
        Assert.Equal("Undo Entity rotation as quaternion", editor.History.UndoName);
        Assert.Equal(document.Text(), File.ReadAllText(file));

        SheetRow turn = window.Rows.Single(row => row.Key == "orient:0");
        Assert.Equal(RotationKeying.Quaternion, window.RotationOf(turn));
        window.Fold(turn);
        SheetRow[] axes = [.. window.Rows.Where(row => row.IsAngle)];
        Assert.Equal(["x", "y", "z"], axes.Select(row => row.Label));
        Assert.Equal((0f, 30f, 0f), (MathF.Round(window.AngleOf(axes[0]), 2), MathF.Round(window.AngleOf(axes[1]), 2), MathF.Round(window.AngleOf(axes[2]), 2)));
        window.SeekFrame(3f / 12f);
        Assert.Equal(45f, window.AngleOf(axes[2]), 2);

        Assert.True(window.SetAngle(axes[0], 20f));
        Assert.Equal([0f, 3f / 12f, 0.5f], window.Document!.Orientations[0].Keys.Select(key => key.Time));
        Assert.Equal((20f, 30f, 45f), (MathF.Round(window.AngleOf(axes[0]), 2), MathF.Round(window.AngleOf(axes[1]), 2), MathF.Round(window.AngleOf(axes[2]), 2)));
        Assert.Equal("Undo Entity Rotation keyed", editor.History.UndoName);
        Assert.False(window.SetAngle(angle, 20f));

        window.KeyRotationAs(turn, RotationKeying.EulerAngles);
        document = window.Document!;
        Assert.Empty(document.Orientations);
        Assert.Equal([0f, 20f, 0f], document.Curves.Single(curve => curve.Field == "Transform.rotation.x").Keys.Select(key => MathF.Round(key.Value, 2)));
        Assert.Equal([30f, 30f, 30f], document.Curves.Single(curve => curve.Field == "Transform.rotation.y").Keys.Select(key => MathF.Round(key.Value, 2)));
        ClipCurve about = document.Curves.Single(curve => curve.Field == "Transform.rotation.z");
        Assert.Equal([0f, 45f, 90f], about.Keys.Select(key => MathF.Round(key.Value, 2)));
        Assert.Equal(KeyEase.Constant, about.Keys[2].Ease);
        Assert.Equal("Undo Entity rotation as Euler angles", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(3, Assert.Single(window.Document!.Orientations).Keys.Count);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Empty(window.Document!.Orientations);
        Assert.Equal("Transform.rotation.z", Assert.Single(window.Document.Curves).Field);
    }

    /// <summary>
    /// With the Animation window drawing its clip on the scene, an edit of what the clip animates keys
    /// it at the playhead in place of the edit, and the rest is the scene's: the Inspector shows the
    /// turn the clip keys, 45 about Y, tinted, and 300 typed is keyed between the keys and shown as 300;
    /// on a key, its value is given; an angle the clip has no curve of turns the object, none of the
    /// clip's turn with it. A handle's turn keys the clip, a whole drag one step of Ctrl+Z, and Escape
    /// puts it back; a move the clip has no curve of moves the object; with Record on, a move keys the
    /// one axis moved, the object left where it is.
    /// </summary>
    [Fact]
    public void AnEditOfWhatTheClipAnimatesKeysIt()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        Show(editor);
        Show(editor);
        ulong box = editor.Hierarchy.SelectedId;
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        // Keyed about Y: 0 at the start, 90 at half a second.
        string file = Path.Combine(Assets, window.Clip!.Path);
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(file));
        written.Curves.Add(new ClipCurve("Transform.rotation.y", false, [new CurveKey(0f, 0f), new CurveKey(0.5f, 90f)]));
        File.WriteAllText(file, written.Text());
        editor.AnimationClipSaved(window.Clip.Path);
        void At(float time)
        {
            window.SeekFrame(time);
            window.Tick(0f, shown: true);
            Show(editor);
            Show(editor);
        }

        At(0.25f);
        Assert.True(window.PosesScene);
        AnglesRow Rotation() => editor.Inspector.Sections.SelectMany(section => section.Rows ?? []).OfType<AnglesRow>().Single();
        Assert.Equal(45d, Rotation()[1], 2);
        Assert.Contains("Transform/rotation", editor.Inspector.Animated);
        Assert.True(Rotation().Animated);
        Assert.DoesNotContain("Transform/translation", editor.Inspector.Animated);

        // Typed: keyed between the keys at the angle typed, the object's own turn untouched.
        ClipCurve Turn() => window.Document!.Curves.Single(curve => curve.Field == "Transform.rotation.y");
        Transform Own() => Read<Transform>(world, box, world.Transform().Id);
        Rotation().Set(1, 300);
        Assert.Equal([0f, 0.25f, 0.5f], Turn().Keys.Select(key => key.Time));
        Assert.Equal(300f, Turn().Keys[1].Value, 3);
        Assert.Equal("Undo Entity rotation keyed", editor.History.UndoName);
        Assert.Equal(1f, Own().RotationW, 5);
        Show(editor);
        Show(editor);
        Assert.Equal(300d, Rotation()[1], 2);

        // Shown as the clip keys it, not as its turn reads back, -60, once the angle typed is let go of.
        At(0.5f);
        for (int capture = 0; capture <= FieldValueViewModel.Patience; capture++)
        {
            Show(editor);
        }

        At(0.25f);
        Assert.Equal(300d, Rotation()[1], 2);

        // On a key: its value, and no key more.
        At(0.5f);
        Rotation().Set(1, 120);
        Assert.Equal([0f, 0.25f, 0.5f], Turn().Keys.Select(key => key.Time));
        Assert.Equal(120f, Turn().Keys[2].Value, 3);

        // An angle the clip has no curve of: the object's own, turned 30 about X and not about Y.
        At(0.5f);
        Rotation().Set(0, 30);
        Assert.DoesNotContain(window.Document!.Curves, curve => curve.Field == "Transform.rotation.x");
        Assert.Equal(120f, Turn().Keys[2].Value, 3);
        (double x, double y, double z) = EulerAngles.FromQuaternion(Own().RotationX, Own().RotationY, Own().RotationZ, Own().RotationW);
        Assert.Equal((30d, 0d, 0d), (Math.Round(x, 2), Math.Round(y, 2), Math.Round(z, 2)));
        Show(editor);
        Show(editor);

        // A handle's turn about Y, from where the object is drawn: keys the clip, one step a drag.
        var overlay = new WorldOverlay(world);
        HandlePlacement drawn = Assert.Single(editor.SceneActions.AsDrawn(overlay.Placements([box])));
        Placed start = new(box, drawn.Translation, drawn.Rotation, drawn.Scale);
        Quaternion About(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        int steps = editor.History.Count;
        IReadOnlyList<Placed> before = [start];
        uint held = 7;
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Rotate, before, [start with { Rotation = About(10f) * start.Rotation }]));
        editor.History.Hold(held);
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Rotate, before, [start with { Rotation = About(20f) * start.Rotation }]));
        editor.History.Hold(held);
        Assert.Equal(140f, Turn().Keys[2].Value, 2);
        Assert.Equal(steps + 1, editor.History.Count);
        Assert.Equal(30d, Math.Round(EulerAngles.FromQuaternion(Own().RotationX, Own().RotationY, Own().RotationZ, Own().RotationW).X, 2));
        editor.History.Hold(0);

        // Another drag let go of with Escape: the clip as it was, and nothing more to undo.
        before = [start with { Rotation = About(20f) * start.Rotation }];
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Rotate, before, [start with { Rotation = About(30f) * start.Rotation }]));
        editor.History.Hold(held);
        Assert.Equal(150f, Turn().Keys[2].Value, 2);
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Rotate, before, before));
        editor.History.Hold(0);
        Assert.Equal(140f, Turn().Keys[2].Value, 2);
        Assert.Equal(steps + 1, editor.History.Count);
        editor.History.Undo.Execute();
        Assert.Equal(120f, Turn().Keys[2].Value, 3);

        // Moved: the clip has no curve of its place, so the object is moved.
        Placed now = start with { Translation = Vector3.Zero };
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Move, [now], [now with { Translation = new Vector3(3f, 0f, 0f) }]));
        editor.History.Hold(0);
        Assert.Equal(3f, Own().TranslationX);
        Assert.DoesNotContain(window.Document!.Curves, curve => curve.Field.StartsWith("Transform.translation", StringComparison.Ordinal));

        // With Record on, up two: the one axis moved keyed, from where the object is at the clip's start.
        Assert.True(window.SetRecording(true));
        now = now with { Translation = new Vector3(3f, 0f, 0f) };
        Assert.True(editor.SceneActions.Handled(overlay, SceneTool.Move, [now], [now with { Translation = new Vector3(3f, 2f, 0f) }]));
        editor.History.Hold(0);
        ClipCurve up = Assert.Single(window.Document!.Curves, curve => curve.Field.StartsWith("Transform.translation", StringComparison.Ordinal));
        Assert.Equal("Transform.translation.y", up.Field);
        Assert.Equal([(0f, 0f), (0.5f, 2f)], up.Keys.Select(key => (key.Time, key.Value)));
        Assert.Equal((3f, 0f), (Own().TranslationX, Own().TranslationY));
    }

    /// <summary>
    /// A light's numbers and color the clip animates, edited with Record off while the window draws
    /// the clip on the scene, are keyed, the light's own untouched, a color whole; a number of it the
    /// clip has no curve of is the light's own. The Inspector shows the clip's, tinted.
    /// </summary>
    [Fact]
    public void ALightsValuesTheClipAnimatesAreKeyed()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.PointLight, null));
        Show(editor);
        Show(editor);
        ulong lamp = editor.Hierarchy.SelectedId;
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        string file = Path.Combine(Assets, window.Clip!.Path);
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(file));
        written.Curves.Add(new ClipCurve("PointLight.intensity", false, [new CurveKey(0f, 1000f), new CurveKey(0.5f, 2000f)]));
        foreach (string part in new[] { "r", "g", "b" })
        {
            written.Curves.Add(new ClipCurve($"PointLight.color.{part}", false, [new CurveKey(0f, 1f)]));
        }

        File.WriteAllText(file, written.Text());
        editor.AnimationClipSaved(window.Clip.Path);
        window.SeekFrame(0.25f);
        window.Tick(0f, shown: true);
        Show(editor);
        Show(editor);

        ComponentViewModel Light() => Assert.Single(editor.Inspector.Components, component => component.Name == "PointLight");
        FieldValueViewModel Number(string name) => Light().Fields.Single(field => field.Name == name).Values.Single();
        Assert.Equal(1500d, Number("intensity").Value, 2);
        Assert.Contains("PointLight/intensity", editor.Inspector.Animated);
        Assert.Contains("PointLight/color", editor.Inspector.Animated);
        Assert.DoesNotContain("PointLight/range", editor.Inspector.Animated);

        ComponentId light = Light().Id;
        float Held(FieldValueViewModel value)
        {
            byte[] bytes = new byte[world.LayoutOf(light)!.Size];
            world.ReadComponent(lamp, light, bytes);
            return BitConverter.ToSingle(bytes, value.Offset);
        }

        FieldValueViewModel intensity = Number("intensity");
        float own = Held(intensity);
        editor.Do(new FieldChange(new FieldEdit(lamp, light, intensity.Offset, intensity.Kind, 1500.0), new FieldEdit(lamp, light, intensity.Offset, intensity.Kind, 1800.0), "intensity"));
        ClipCurve Curve(string field) => window.Document!.Curves.Single(curve => curve.Field == field);
        Assert.Equal([1000f, 1800f, 2000f], Curve("PointLight.intensity").Keys.Select(key => key.Value));
        Assert.Equal(own, Held(intensity));

        // The color, red alone changed: keyed whole at the playhead, as a color is one value.
        string before = window.Document!.Text();
        editor.Do(new ChoiceChange(lamp, light, "color", """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}""", """{"Srgba":{"red":0.5,"green":1.0,"blue":1.0,"alpha":1.0}}""", "color"));
        Assert.Equal((0.5f, 1f, 1f), (Curve("PointLight.color.r").Sample(0.25f), Curve("PointLight.color.g").Sample(0.25f), Curve("PointLight.color.b").Sample(0.25f)));
        Assert.Equal(2, Curve("PointLight.color.g").Keys.Count);
        Assert.NotEqual(before, window.Document.Text());
        Assert.DoesNotContain("\"red\":0.5", world.ChoicesIn(lamp, light)["color"], StringComparison.Ordinal);

        // The range, which the clip does not write: the light's own.
        FieldValueViewModel range = Number("range");
        editor.Do(new FieldChange(new FieldEdit(lamp, light, range.Offset, range.Kind, range.Value), new FieldEdit(lamp, light, range.Offset, range.Kind, 7.0), "range"));
        Assert.Equal(7f, Held(range));
        Assert.DoesNotContain(window.Document!.Curves, curve => curve.Field == "PointLight.range");

        // Both in one change: the intensity keyed, the range the light's own.
        editor.Do(new FieldsChange(
            [new FieldEdit(lamp, light, intensity.Offset, intensity.Kind, 1800.0), new FieldEdit(lamp, light, range.Offset, range.Kind, 7.0)],
            [new FieldEdit(lamp, light, intensity.Offset, intensity.Kind, 1900.0), new FieldEdit(lamp, light, range.Offset, range.Kind, 8.0)],
            "light"));
        Assert.Equal([1000f, 1900f, 2000f], Curve("PointLight.intensity").Keys.Select(key => key.Value));
        Assert.Equal((own, 8f), (Held(intensity), Held(range)));

        // An AI agent's values are refused while the window shows its clip, and while it records, as they would be
        // keyed from what the Inspector shows of the entity picked; what is not a value is done.
        int steps = editor.History.Count;
        var agents = new FieldChange(new FieldEdit(lamp, light, range.Offset, range.Kind, 8.0), new FieldEdit(lamp, light, range.Offset, range.Kind, 9.0), "range");
        Assert.Equal(
            "the Animation window shows its clip on the scene, which keys what is set into the clip: ask the developer to stop previewing it first",
            editor.DoForAgent(agents, values: true));
        Assert.True(window.SetRecording(true));
        Assert.Equal("the Animation window records, keying what is set into its clip: ask the developer to stop recording first", editor.DoForAgent(agents, values: true));
        Assert.Equal((steps, 8f), (editor.History.Count, Held(range)));
        Assert.Null(editor.DoForAgent(new NameChange(lamp, "Point Light", "Lamp")));
        Assert.Equal("Undo Agent: rename", editor.History.UndoName);
    }

    /// <summary>
    /// Add Property lists the game's own fields of what an object under the Animator carries too, keyed
    /// on that object as it holds them; never the engine's own bookkeeping, a scene entity's id.
    /// </summary>
    [Fact]
    public void AddPropertyListsTheFieldsOfWhatIsUnderTheAnimator()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        Show(editor);
        Show(editor);
        ulong root = editor.Hierarchy.SelectedId;
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, editor.Hierarchy.RowOf(root)));
        Show(editor);
        Show(editor);
        ulong child = editor.Hierarchy.SelectedId;
        ComponentType<Stride> stride = world.RegisterComponent<Stride>([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Grounded", 4, FieldKind.Bool, 1)], "Acme.Game.Stride");
        Assert.True(world.AddComponent(child, stride.Id));
        world.WriteComponent(child, stride.Id, 0, BitConverter.GetBytes(3f));
        Abyss.Core.Scenes.SceneEntityId.Register(world);
        Assert.DoesNotContain(world.CurveFields(), field => field.StartsWith("SceneEntityId", StringComparison.Ordinal));
        editor.Select(root);
        Show(editor);
        Show(editor);
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        UiAnimated under = Assert.Single(window.Animated, each => each.Entity == child);
        PropertyChoice speed = Assert.Single(window.PropertyChoices(), choice => choice.Of == under && choice.Name == "Speed");
        Assert.Equal(("Acme.Game.Stride", "Acme.Game.Stride.Speed"), (speed.Component, speed.Field));
        Assert.DoesNotContain(window.PropertyChoices(), choice => choice.Component == "SceneEntityId");

        window.Add(speed);
        ClipCurve curve = Assert.Single(window.Document!.Curves);
        Assert.Equal((under.Path, "Acme.Game.Stride.Speed", 3f), (curve.Path, curve.Field, curve.Keys[0].Value));
    }

    /// <summary>
    /// A clip's curves are kept in the order the dopesheet lists them, in its file too: Position added
    /// after Scale goes before it. A key pasted onto a curve the clip no longer has makes the curve again
    /// in its place, and the pasted key is picked on it.
    /// </summary>
    [Fact]
    public void AClipsCurvesAreKeptInTheOrderTheyAreListed()
    {
        (EditorViewModel editor, _, _) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        Show(editor);
        Show(editor);
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        UiAnimated self = Assert.Single(window.Animated);
        window.AddProperty(self, SceneAnimation.All.Single(property => property.Name == "Scale"));
        window.AddProperty(self, SceneAnimation.All.Single(property => property.Name == "Position"));
        IEnumerable<string> Fields() => window.Document!.Curves.Select(curve => curve.Field);
        string[] place = ["Transform.translation.x", "Transform.translation.y", "Transform.translation.z"];
        string[] size = ["Transform.scale.x", "Transform.scale.y", "Transform.scale.z"];
        Assert.Equal([.. place, .. size], Fields());
        string text = File.ReadAllText(Path.Combine(Assets, window.Clip!.Path));
        Assert.True(text.IndexOf("Transform.translation.x", StringComparison.Ordinal) < text.IndexOf("Transform.scale.x", StringComparison.Ordinal), text);

        // Position's x copied, Position taken off, the key pasted back.
        window.PickMarks([new SheetMark(MarkKind.Key, 0, 0f)]);
        Assert.True(window.CopyPicked());
        Assert.True(window.RemoveRow(window.Rows.Single(row => row.Label == "Position")));
        Assert.Equal(size, Fields());
        Assert.True(window.Paste());
        Assert.Equal([place[0], .. size], Fields());
        SheetMark picked = Assert.Single(window.Marks);
        Assert.Equal(place[0], window.Document!.Curves[picked.Curve].Field);
    }

    /// <summary>
    /// Add Property lists the game's own fields of the components the Animator's object carries, by
    /// the field's name under its component - never a field of a component it does not carry - beside
    /// its own values, each choice told from the others; one picked is put on the clip.
    /// </summary>
    [Fact]
    public void AddPropertyListsTheFieldsOfWhatTheObjectCarries()
    {
        (EditorViewModel editor, World world, _, ulong sprite) = Animated();
        ComponentType<Stride> stride = world.RegisterComponent<Stride>([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Grounded", 4, FieldKind.Bool, 1)], "Acme.Game.Stride");
        world.RegisterComponent<Hatch>([new ComponentFieldSpec("Open", 0, FieldKind.F32, 1)], "Acme.Game.Hatch");
        Assert.True(world.AddComponent(sprite, stride.Id));
        Show(editor);
        Show(editor);

        AnimationWindowViewModel window = editor.AnimationWindow;
        IReadOnlyList<PropertyChoice> choices = window.PropertyChoices();
        Assert.Contains(choices, choice => (choice.Name, choice.Component, choice.Field) == ("Speed", "Acme.Game.Stride", "Acme.Game.Stride.Speed"));
        Assert.Contains(choices, choice => choice.Name == "Grounded");
        Assert.DoesNotContain(choices, choice => choice.Field is { } field && field.Contains("Hatch", StringComparison.Ordinal));
        Assert.Contains(choices, choice => (choice.Name, choice.Component) == ("Position", "Transform"));
        Assert.Equal(choices.Count, choices.Select(choice => choice.Key).Distinct().Count());

        window.Add(choices.Single(choice => choice.Name == "Speed"));
        Assert.Contains(window.Document!.Curves, curve => curve.Field == "Acme.Game.Stride.Speed");
    }

    /// <summary>
    /// A game's vector is one property in Add Property, its axes keyed together from what the object
    /// holds and grouped under its name in the dopesheet, as a place's are. A game's turn, its
    /// Quaternion, is keyed as a transform's rotation is: by its angles, X, Y and Z, never its W, from
    /// the angles it holds; its row keys it as quaternions or as angles; and while the clip is drawn the
    /// Inspector shows the clip's turn at the playhead as the curves key it, tinted, and an angle typed
    /// there keys it, the object's own turn untouched.
    /// </summary>
    [Fact]
    public void AGamesVectorAndTurnAreKeyedAsAPlaceAndARotationAre()
    {
        (EditorViewModel editor, World world, _, ulong sprite) = Animated();
        ComponentType<Gait> gait = world.RegisterComponent<Gait>(
            [
                new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1),
                new ComponentFieldSpec("Drift.X", 4, FieldKind.F32, 1),
                new ComponentFieldSpec("Drift.Y", 8, FieldKind.F32, 1),
                new ComponentFieldSpec("Drift.Z", 12, FieldKind.F32, 1),
                new ComponentFieldSpec("Aim.X", 16, FieldKind.F32, 1),
                new ComponentFieldSpec("Aim.Y", 20, FieldKind.F32, 1),
                new ComponentFieldSpec("Aim.Z", 24, FieldKind.F32, 1),
                new ComponentFieldSpec("Aim.W", 28, FieldKind.F32, 1),
            ],
            [new FieldHint("Aim") { Turn = true }],
            "Acme.Game.Gait");
        Assert.True(world.AddComponent(sprite, gait.Id));

        // Drifting up two, and aimed 30 about X.
        var tilted = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 6f);
        var held = new Gait { Drift = new Vector3(0f, 2f, 0f), Aim = tilted };
        world.WriteComponent(sprite, gait.Id, 0, System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref held, 1)));
        Assert.Contains("Acme.Game.Gait.Aim.X", world.CurveFields());
        Assert.DoesNotContain("Acme.Game.Gait.Aim.W", world.CurveFields());
        Assert.Equal(["Acme.Game.Gait.Aim"], world.CurveTurns());
        Show(editor);
        Show(editor);

        AnimationWindowViewModel window = editor.AnimationWindow;
        IReadOnlyList<PropertyChoice> choices = window.PropertyChoices();
        PropertyChoice drift = Assert.Single(choices, choice => choice.Component == "Acme.Game.Gait" && choice.Name == "Drift");
        Assert.Equal(["Acme.Game.Gait.Drift.X", "Acme.Game.Gait.Drift.Y", "Acme.Game.Gait.Drift.Z"], drift.Property!.Fields);
        PropertyChoice aim = Assert.Single(choices, choice => choice.Component == "Acme.Game.Gait" && choice.Name == "Aim");
        Assert.Equal(["Acme.Game.Gait.Aim.X", "Acme.Game.Gait.Aim.Y", "Acme.Game.Gait.Aim.Z"], aim.Property!.Fields);
        Assert.Contains(choices, choice => choice.Component == "Acme.Game.Gait" && choice.Name == "Speed" && choice.Field == "Acme.Game.Gait.Speed");
        Assert.DoesNotContain(choices, choice => choice.Name.StartsWith("Drift.", StringComparison.Ordinal) || choice.Name.StartsWith("Aim.", StringComparison.Ordinal));

        window.Add(drift);
        window.Add(aim);
        float First(string field) => window.Document!.Curves.Single(curve => curve.Field == field).Keys[0].Value;
        Assert.Equal(2f, First("Acme.Game.Gait.Drift.Y"));
        Assert.Equal(30f, First("Acme.Game.Gait.Aim.X"), 3);
        SheetRow drifting = Assert.Single(window.Rows, row => row.Label == "Drift");
        Assert.True(drifting.Foldable);
        Assert.Equal(3, drifting.Curves.Count);
        Assert.Null(drifting.Turn);

        // The turn's row keys it as quaternions, a track naming its field, and back.
        SheetRow aiming = Assert.Single(window.Rows, row => row.Label == "Aim");
        Assert.Equal(ClipTurn.Of("Acme.Game.Gait.Aim"), aiming.Turn);
        Assert.Equal(RotationKeying.EulerAngles, window.RotationOf(aiming));
        window.KeyRotationAs(aiming, RotationKeying.Quaternion);
        ClipOrientation track = Assert.Single(window.Document!.Orientations);
        Assert.Equal("Acme.Game.Gait.Aim", track.Field);
        Assert.DoesNotContain(window.Document.Curves, curve => curve.Field.StartsWith("Acme.Game.Gait.Aim", StringComparison.Ordinal));
        Assert.Equal(RotationKeying.Quaternion, window.RotationOf(Assert.Single(window.Rows, row => row.Key == "orient:0")));
        Assert.Equal("Undo coins aim as quaternion", editor.History.UndoName);
        editor.History.Undo.Execute();
        Assert.Empty(window.Document!.Orientations);

        // Keyed about Y too: 0 at the start, 90 at half a second.
        string file = Path.Combine(Assets, window.Clip!.Path);
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(file));
        int about = written.Curves.FindIndex(curve => curve.Field == "Acme.Game.Gait.Aim.Y");
        written.Curves[about] = written.Curves[about] with { Keys = [new CurveKey(0f, 0f), new CurveKey(0.5f, 90f)] };
        File.WriteAllText(file, written.Text());
        editor.AnimationClipSaved(window.Clip.Path);
        window.SeekFrame(0.25f);
        window.Tick(0f, shown: true);
        Show(editor);
        Show(editor);

        FieldViewModel Turn() => Assert.Single(editor.Inspector.Components, component => component.Name == "Acme.Game.Gait").Fields.Single(field => field.Name == "Aim");
        Assert.True(Turn().Animated);
        AnglesRow angles = Turn().Angles!;
        Assert.Equal((30d, 45d, 0d), (Math.Round(angles[0], 2), Math.Round(angles[1], 2), Math.Round(angles[2], 2)));

        // Typed: keyed between the keys at the angle typed, the object's own turn untouched.
        angles.Set(1, 300);
        ClipCurve Y() => window.Document!.Curves.Single(curve => curve.Field == "Acme.Game.Gait.Aim.Y");
        Assert.Equal([0f, 0.25f, 0.5f], Y().Keys.Select(key => key.Time));
        Assert.Equal(300f, Y().Keys[1].Value, 3);
        Quaternion own = Read<Gait>(world, sprite, gait.Id).Aim;
        Assert.True(EulerAngles.Same((own.X, own.Y, own.Z, own.W), (tilted.X, tilted.Y, tilted.Z, tilted.W)), $"{own}");
        Show(editor);
        Show(editor);
        Assert.Equal(300d, Math.Round(Turn().Angles![1], 2));

        // Shown as the clip keys it, not as its turn reads back, once the angle typed is let go of.
        window.SeekFrame(0.5f);
        window.Tick(0f, shown: true);
        for (int capture = 0; capture <= FieldValueViewModel.Patience; capture++)
        {
            Show(editor);
        }

        window.SeekFrame(0.25f);
        window.Tick(0f, shown: true);
        Show(editor);
        Show(editor);
        Assert.Equal(300d, Math.Round(Turn().Angles![1], 2));
    }

    private static GlobalTransform Drawn(World world, ulong entity) => Read<GlobalTransform>(world, entity, world.GlobalTransform().Id);

    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[System.Runtime.CompilerServices.Unsafe.SizeOf<T>()];
        world.ReadComponent(entity, component, bytes);
        return System.Runtime.InteropServices.MemoryMarshal.Read<T>(bytes);
    }

    /// <summary>
    /// Create, for a picked sprite with no Animator: a clip named after it and a controller with a state
    /// playing it beside it, and the Animator added and given the controller, an undo each; again, for
    /// one whose controller is there, another clip, and a state for it in that controller. Each made in
    /// the folder the Project panel has open.
    /// </summary>
    [Fact]
    public void CreateMakesAClipAControllerAndAnAnimator()
    {
        (EditorViewModel editor, World world, SceneId scene) = Editor();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing(Coins, editor.SpriteEditor.Slices[0]), null));
        Show(editor);
        Show(editor);
        ulong sprite = editor.Hierarchy.SelectedId;
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.Equal((sprite, false), (window.Entity, window.HasAnimator));
        Assert.Null(window.Clip);
        Assert.Equal("To begin animating coins_0, create an Animation Clip.", window.Empty);
        Assert.Null(window.WhyNotCreate);

        Assert.True(window.Create());
        Assert.True(File.Exists(Path.Combine(Assets, "coins_0.anim")), "in the folder the Project panel has open, the assets' own at first");
        Assert.True(File.Exists(Path.Combine(Assets, "coins_0.controller")));
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        SceneComponent animator = SceneFile.Capture(world, scene).Document.Entities[0].Components.Single(component => component.Name == "Animator");
        Assert.Equal(editor.Project.Database.IdOf("coins_0.controller"), animator.Fields.Single(field => field.Name == "controller").Reference!.Guid);
        Assert.Equal("coins_0.anim", window.Clip?.Path);
        Assert.Empty(window.Frames);

        // Again: another clip, and a state for it in the same controller.
        Assert.True(window.Create());
        Assert.True(File.Exists(Path.Combine(Assets, "coins_01.anim")));
        ControllerDocument controller = ControllerDocument.Parse(File.ReadAllText(Path.Combine(Assets, "coins_0.controller")));
        Assert.Equal(["coins_0", "coins_01"], controller.Layers[0].States.Select(state => state.Name));
        Assert.Equal("coins_01.anim", window.Clip?.Path);
        Assert.Equal(2, window.Clips.Count);
        Assert.Equal("Undo add coins_01", editor.History.UndoName);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets")!);
        Assert.Contains(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.AssetPath == "coins_01.anim");

        // Named after an entity whose name a file cannot hold all of: what it cannot, underscores.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing(Coins, editor.SpriteEditor.Slices[1]), null));
        Show(editor);
        Show(editor);
        editor.Hierarchy.Edits.BeginRename(editor.Hierarchy.Entities.Single(row => row.Id == editor.Hierarchy.SelectedId));
        editor.Hierarchy.Edits.RenameText = "Coin.Gold#2";
        editor.Hierarchy.Edits.EndRename(true);
        Show(editor);
        Show(editor);
        Assert.True(window.Create());
        Assert.True(File.Exists(Path.Combine(Assets, "Coin_Gold_2.anim")));

        // In the folder the Project panel has open, where the person is looking, the controller beside it.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing(Coins, editor.SpriteEditor.Slices[2]), null));
        Show(editor);
        Show(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        Assert.True(window.Create());
        Assert.StartsWith("sprites/", window.Clip?.Path, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Assets, window.Clip!.Path)));
        Assert.True(File.Exists(Path.ChangeExtension(Path.Combine(Assets, window.Clip.Path), ".controller")));
        Assert.Contains(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.AssetPath == window.Clip.Path);
    }

    /// <summary>An edit in the window is read again by the world at once: what plays the clip plays it as it is now.</summary>
    [Fact]
    public void AnEditIsPlayedAsItIsNow()
    {
        (EditorViewModel editor, World world, _, _) = Animated();
        ClipId clip = world.LoadClip("sprites/coins.anim");
        Assert.Empty(world.EventsOf(clip));

        editor.AnimationWindow.SeekFrame(2f / 12f);
        editor.AnimationWindow.Lanes.AddEvent("Footstep");
        Assert.Equal(("Footstep", 2f / 12f), (Assert.Single(world.EventsOf(clip)).Type, world.EventsOf(clip)[0].Time));
        editor.History.Undo.Execute();
        Assert.Empty(world.EventsOf(clip));
    }

    /// <summary>
    /// Another entity picked before the Animator Create asked for is given its controller: the
    /// request goes, and the entity picked keeps the controller it had.
    /// </summary>
    [Fact]
    public void AnAnimatorAskedForGoesWhenAnotherEntityIsPicked()
    {
        (EditorViewModel editor, _, _, ulong first) = Animated();
        AssetGuid had = editor.AnimationWindow.Controller;
        Assert.True(had.Known);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing(Coins, editor.SpriteEditor.Slices[1]), null));
        Show(editor);
        Show(editor);
        Assert.True(editor.AnimationWindow.Create());

        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == first));
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        Assert.Equal((first, had), (editor.AnimationWindow.Entity, editor.AnimationWindow.Controller));
    }

    /// <summary>Create makes the clip and its controller in the open scene's folder, and asks for the Animator.</summary>
    [Fact]
    public void CreateMakesTheClipInTheScenesFolder()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "levels"));
        var database = AssetDatabase.Open(Assets);
        var window = new AnimationWindowViewModel(new Nowhere(), () => database, () => [], () => [], () => "levels", () => { });
        AnimateRequest? wanted = null;
        window.AnimatorWanted += request => wanted = request;

        window.Follow(7, "Hero", animator: false, AssetGuid.None);
        Assert.True(window.Create());
        Assert.True(File.Exists(Path.Combine(Assets, "levels", "Hero.anim")));
        Assert.Equal((7UL, "levels/Hero.controller"), (wanted?.Entity, wanted?.Controller));
    }

    /// <summary>A clip file's inspector edits its Samples and its Loop, each one change written and taken back.</summary>
    [Fact]
    public void AClipFilesInspectorEditsItsSamplesAndLoop()
    {
        (EditorViewModel editor, _, _, _) = Animated();
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        AssetEntryViewModel file = Assert.Single(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.IsAnimationClip);
        editor.Project.Click(file, false, false);
        AnimationClipFileViewModel inspected = Assert.IsType<AnimationClipFileViewModel>(editor.Project.Inspected);
        Assert.True(inspected.Editable);

        Assert.True(inspected.SetSamples(6f));
        Assert.Equal(("6", "0.58 s"), (inspected.Samples, inspected.Length));
        Assert.True(inspected.SetLoop(false));
        Assert.False(inspected.Loops);
        Assert.False(AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim"))).Loop);
        Assert.Equal("Undo coins loop", editor.History.UndoName);
        Assert.False(inspected.SetLoop(false), "as it is");
        Assert.False(inspected.SetSamples(-1f));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(("12", true), (inspected.Samples, inspected.Loops));
        Assert.Equal(12f, editor.AnimationWindow.Samples);
        Assert.False(new AnimationClipFileViewModel("x.anim", Path.Combine(Assets, "sprites", "coins.anim")).Editable, "with nothing to take an edit");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}

/// <summary>What a test reads of a window's lanes.</summary>
internal static class AnimationWindowRead
{
    /// <summary>The curve picked, or null.</summary>
    public static int? PickedCurveOrNull(this AnimationWindowViewModel window) => window.Timeline.PickedCurve;

    /// <summary>The dopesheet's Sprite row.</summary>
    public static SheetRow SpriteRow(AnimationWindowViewModel window) => window.Rows.Single(row => row.Kind == SheetRowKind.Sprite);
}

/// <summary>A game's component a test's sprite does not carry: a hatch, how far open.</summary>
public struct Hatch
{
    /// <summary>How far open, from 0 to 1.</summary>
    public float Open;
}

/// <summary>A game's component with a vector and a turn: how fast it goes, which way it drifts and where it aims.</summary>
public struct Gait
{
    /// <summary>How fast it goes.</summary>
    public float Speed;

    /// <summary>Which way it drifts.</summary>
    public Vector3 Drift;

    /// <summary>Where it aims.</summary>
    public Quaternion Aim;
}
