using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Animation window: its ruler, the curves' lines, a picked sprite's clip edited, the dope
/// sheet and the curves view.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Animation window's ruler is labeled a frame apart where there is room, or a few frames
    /// that divide a second, or whole seconds: the fewest that leave room between two labels.
    /// </summary>
    [Fact]
    public void TheAnimationRulerIsLabelledWhereThereIsRoom()
    {
        Assert.Equal(
            [1, 2, 3, 4, 6, 12, 36],
            new[] { 50f, 25f, 15f, 12f, 8f, 4f, 1.5f }.Select(perFrame => Panels.LabelEvery(perFrame, 12, 40f)));
        Assert.Equal(10, Panels.LabelEvery(9f, 10, 40f));
        Assert.Equal(12, Panels.LabelEvery(0f, 12, 40f));
    }

    /// <summary>The Window menu lists Animation and Animator side by side, so one is found beside the other.</summary>
    [Fact]
    public void TheWindowMenuListsAnimationBesideAnimator()
    {
        int animation = Panels.PanelTitles.ToList().IndexOf(Panels.AnimationPanel);
        Assert.True(animation >= 0);
        Assert.Equal(Panels.Animator, Panels.PanelTitles[animation + 1]);
    }

    /// <summary>The Curves view's lines are a round step apart: 1, 2 or 5 of a power of ten, at least as far as asked.</summary>
    [Fact]
    public void TheCurvesViewsLinesAreARoundStepApart()
    {
        Assert.Equal(
            [0.5f, 2f, 5f, 20f, 100f, 0.2f],
            new[] { 0.3f, 1.5f, 3f, 12f, 100f, 0.15f }.Select(Panels.RoundStep));
        Assert.Equal(1f, Panels.RoundStep(0f));
        Assert.Equal(1f, Panels.RoundStep(float.NaN));
    }

    /// <summary>
    /// The Animation window, opened, follows the picked sprite's clip: its frames on the Sprite lane,
    /// one picked by a click and taken out with Delete, put back with Ctrl+Z; the ruler moving the
    /// playhead on a whole frame; Play and Loop; a slice dropped on the lane put in where it lands; the
    /// sprite drawn at the playhead while the window is shown, and no more once it is closed.
    /// </summary>
    [Fact]
    public void TheAnimationWindowEditsThePickedSpritesClip()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SpriteSlice[] slices =
        [
            new(0x0000_0000_0000_0011, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero),
            new(0x0000_0000_0000_0022, "silver", 38, 6, 20, 20, Vector2.Zero, Vector4.Zero),
        ];

        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices));

        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        Assert.True(editor.Animate([new DraggedFrame("sprites/coins.tga", slices[0]), new DraggedFrame("sprites/coins.tga", slices[1])], null));
        editor.Refresh();
        editor.Show();
        editor.Refresh();
        editor.Show();
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        var panels = new Panels(editor)
        {
            Overlay = new WorldOverlay(world),
            UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels),
        };
        Settle(gui, panels);
        Assert.False(panels.IsOpen(Panels.AnimationPanel), "it starts closed");
        Assert.Null(panels.PlaceOfAnimationItem("ruler"));

        panels.Show(Panels.AnimationPanel);
        Settle(gui, panels);
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.Equal("sprites/coins.anim", window.Clip?.Path);
        Assert.NotNull(panels.PlaceOfAnimationItem("ruler"));
        Assert.NotNull(panels.PlaceOfAnimationItem("sprite-lane"));
        Assert.True(window.Previewing, "the sprite drawn at the playhead");

        // Each row named by what it animates in a column left of the lanes, whose edge is dragged.
        (Vector2 spriteMin, Vector2 spriteMax) = Assert.NotNull(panels.PlaceOfAnimationItem("sprite-lane"));
        (Vector2 nameMin, Vector2 nameMax) = Assert.NotNull(panels.PlaceOfAnimationItem("name:sprite-lane"));
        Assert.True(nameMax.X <= spriteMin.X && nameMin.Y == spriteMin.Y, $"{nameMin}-{nameMax} beside {spriteMin}");
        Assert.Contains(Places(Icons.ImageSquare), place => place.TopLeft.X < spriteMin.X && place.TopLeft.Y >= spriteMin.Y && place.TopLeft.Y < spriteMax.Y);
        Assert.NotNull(panels.PlaceOfAnimationItem("name:events-lane"));
        float lanesFrom = Assert.NotNull(panels.AnimationAxis).Left;
        Vector2 edge = Center(Assert.NotNull(panels.PlaceOfAnimationItem("names-edge")));
        Drag(gui, panels, edge.X, edge.Y);
        Settle(gui, panels);
        Assert.Equal(lanesFrom + 40f, Assert.NotNull(panels.AnimationAxis).Left, 1);
        window.Lanes.AddCurve("Footing.Plant");
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfAnimationItem("name:curve:0"));
        window.Lanes.RemoveCurve(0);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfAnimationItem("name:curve:0"));

        // A frame picked and taken out, and put back.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("frame:1"))));
        Settle(gui, panels);
        Assert.True(window.IsPicked(1));
        Press(gui, panels, Key.Delete);
        Settle(gui, panels);
        Assert.Single(window.Frames);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Settle(gui, panels);
        Assert.Equal(2, window.Frames.Count);

        // The ruler moves the playhead, on a whole frame.
        (Vector2 rulerMin, Vector2 rulerMax) = Assert.NotNull(panels.PlaceOfAnimationItem("ruler"));
        (float left, float width, float start, float length) = Assert.NotNull(panels.AnimationAxis);
        float second = left + ((1.2f / 12f - start) / length * width);
        Click(gui, panels, second, (rulerMin.Y + rulerMax.Y) / 2f);
        Settle(gui, panels);
        Assert.Equal(1f / 12f, window.Timeline.Time, 4);
        Assert.Equal(1, window.FrameNumber);

        // Play, and Loop.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("play"))));
        Settle(gui, panels);
        Assert.True(window.Timeline.Playing);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("play"))));
        Settle(gui, panels);
        Assert.False(window.Timeline.Playing);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("loop"))));
        Settle(gui, panels);
        Assert.False(window.Loop);

        float X(float time) => left + ((time - start) / length * width);

        // A slice dragged from the Project panel, beside it in the dock: rested on the window's tab
        // until the window comes forward, then dropped on the lane at the second frame, in its place.
        Vector2 onSecond = Center(Assert.NotNull(panels.PlaceOfAnimationItem("frame:1")));
        (Vector2 corner, _) = Assert.NotNull(panels.PlaceOf(Panels.AnimationPanel));
        (Vector2 tabMin, Vector2 tabMax) = Assert.Single(Places(Icons.FilmStrip), place => place.TopLeft.Y >= corner.Y && place.TopLeft.Y < corner.Y + ImGui.GetFrameHeight());
        Vector2 tab = (tabMin + tabMax) / 2f;
        panels.Show(Panels.Project);
        editor.Project.Unfold(Assert.Single(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.Flavor == AssetFlavor.Image), true);
        Settle(gui, panels);
        Assert.False(panels.IsShowing(Panels.AnimationPanel));
        Vector2 gold = Middle(panels, "assets/sprites/coins.tga#" + slices[0].IdText);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(gold.X, gold.Y));
        }

        Frame(gui, panels, GuiInputProbe.At(gold.X, gold.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 10; step++)
        {
            Vector2 at = Vector2.Lerp(gold, tab, step / 10f);
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        for (int frame = 0; frame < 60; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(tab.X, tab.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        for (int step = 1; step <= 10; step++)
        {
            Vector2 at = Vector2.Lerp(tab, onSecond, step / 10f);
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(onSecond.X, onSecond.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.AnimationPanel), "brought forward by resting on its tab");
        Assert.Equal([slices[0].Id, slices[0].Id], window.Frames.Select(frame => frame.Slice!.Value));
        Assert.NotNull(PaintedImage((nint)Panels.AnimationTextures));

        // At 30 samples, which the second frame is not on: dragged a frame on, it is shown where
        // letting go puts it, on a whole frame, and lands there.
        Assert.True(window.SetSamples(30f));
        Settle(gui, panels);
        (left, width, start, length) = Assert.NotNull(panels.AnimationAxis);
        float perFrame = width / length / 30f;
        float landing = window.MovedTime(1, 1);
        Vector2 from = Center(Assert.NotNull(panels.PlaceOfAnimationItem("frame:1")));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 10; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X + (perFrame * 1.1f * step / 10f), from.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Assert.Equal(X(landing) + 1f, Assert.NotNull(panels.PlaceOfAnimationItem("frame:1")).Min.X, 1);
        Frame(gui, panels, GuiInputProbe.At(from.X + (perFrame * 1.1f), from.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(landing, window.Frames[1].Time, 5);

        // Dragged back past the start: shown at the start, onto the first, which it would replace and
        // which is faded meanwhile.
        int back = (int)MathF.Round(window.Frames[1].Time * 30f);
        (Vector2 firstMin, Vector2 firstMax) = Assert.NotNull(panels.PlaceOfAnimationItem("frame:0"));
        from = Center(Assert.NotNull(panels.PlaceOfAnimationItem("frame:1")));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 10; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X - (perFrame * (back + 2.9f) * step / 10f), from.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Assert.Equal(X(0f) + 1f, Assert.NotNull(panels.PlaceOfAnimationItem("frame:1")).Min.X, 1);
        Assert.InRange(LeastPaintedAlpha((nint)Panels.AnimationTextures, firstMin, firstMax), 0.1f, 0.5f);
        Frame(gui, panels, GuiInputProbe.At(from.X - (perFrame * (back + 2.9f)), from.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Single(window.Frames);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Settle(gui, panels);
        Assert.Equal(2, window.Frames.Count);

        // A rectangle dragged from where there is no key, back over the first: that one picked alone.
        (Vector2 laneMin, Vector2 laneMax) = Assert.NotNull(panels.PlaceOfAnimationItem("sprite-lane"));
        float laneY = (laneMin.Y + laneMax.Y) / 2f;
        Vector2 empty = new(X(1f / 12f), laneY);
        Frame(gui, panels, GuiInputProbe.At(empty.X, empty.Y));
        Frame(gui, panels, GuiInputProbe.At(empty.X, empty.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 10; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(float.Lerp(empty.X, laneMin.X + 1f, step / 10f), laneY, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(laneMin.X + 1f, laneY, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal((1, true), (window.PickedCount, window.IsPicked(0)));

        // The wheel over the lanes with Ctrl shows less of the clip.
        float shown = window.ViewLength;
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(empty.X, laneY), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(empty.X, laneY), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.Held(GuiInputProbe.At(empty.X, laneY), GuiInputProbe.Shortcut), 1f), []);
        Frame(gui, panels, GuiInputProbe.At(empty.X, laneY), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);
        Assert.True(window.ViewLength < shown, $"{window.ViewLength} after {shown}");

        // Behind another tab: the sprite drawn as it is; a clip file opened brings it forward.
        panels.Show(Panels.Logs);
        Settle(gui, panels);
        Assert.False(window.Previewing, "not shown");
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        editor.Project.Activate(Assert.Single(editor.Project.Contents.OfType<AssetEntryViewModel>(), entry => entry.IsAnimationClip));
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.AnimationPanel), "brought forward by the clip opened");

        // Closed: the sprite drawn as it is.
        panels.Close(Panels.AnimationPanel);
        Settle(gui, panels);
        Assert.False(window.Previewing);
    }

    /// <summary>
    /// The dopesheet with the pointer and the keys: the wheel scrolls its rows and Shift with it pans,
    /// zooming nothing; a key's diamond clicked is picked and dragged along a frame at a time; a
    /// rectangle across the rows picks the event and the key it covers, which Delete takes out and
    /// Ctrl+C and Ctrl+V copy to the playhead; K keys the row picked by its name, a double-click on
    /// its lane keys it there, its value dragged keys it at the playhead; Escape picks nothing; the
    /// Animator's row folds; Remove Property on a name's menu takes the curve off.
    /// </summary>
    [Fact]
    public void TheDopesheetPicksDragsAndKeysWithThePointerAndTheKeys()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SpriteSlice[] slices =
        [
            new(0x0000_0000_0000_0011, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero),
            new(0x0000_0000_0000_0022, "silver", 38, 6, 20, 20, Vector2.Zero, Vector4.Zero),
        ];

        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices));
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        DraggedFrame[] coins = [new("sprites/coins.tga", slices[0]), new("sprites/coins.tga", slices[1])];
        Assert.True(editor.Animate(coins, null));
        editor.Refresh();
        editor.Show();
        editor.Refresh();
        editor.Show();
        var panels = new Panels(editor)
        {
            Overlay = new WorldOverlay(world),
            UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels),
        };
        Settle(gui, panels);
        panels.Show(Panels.AnimationPanel);
        Settle(gui, panels);

        // Six frames, and Footing.Plant keyed at the start and a frame in.
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.DropFrames([.. coins, .. coins], 2f / 12f));
        window.Fit();
        window.Lanes.AddCurve("Footing.Plant");
        window.SeekFrame(1f / 12f);
        Assert.True(window.SetValues([(0, 3f)]));
        window.Lanes.AddEvent("Footstep");
        window.PickNone();
        Settle(gui, panels);
        (float left, float width, float start, float length) = Assert.NotNull(panels.AnimationAxis);
        float X(float time) => left + ((time - start) / length * width);
        float perFrame = width / length / 12f;
        (Vector2 spriteMin, Vector2 spriteMax) = Assert.NotNull(panels.PlaceOfAnimationItem("sprite-lane"));
        float rowsTop = Assert.NotNull(panels.PlaceOfAnimationItem("ruler")).Max.Y;
        float rowsBottom = Assert.NotNull(panels.PlaceOfAnimationItem("lanes")).Max.Y;
        float before = Assert.NotNull(panels.PlaceOfAnimationItem("curve:0")).Min.Y;
        Assert.True(before + 4f > rowsBottom, "the window is short: the curve's row is under the rows shown");

        // The wheel alone over the rows scrolls them, the curve's row up into sight, and zooms nothing.
        float shown = window.ViewLength;
        float spriteY = (spriteMin.Y + spriteMax.Y) / 2f;
        Frame(gui, panels, GuiInputProbe.At(X(3f / 12f), spriteY));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(X(3f / 12f), spriteY), -2f), []);
        Settle(gui, panels);
        Assert.Equal(shown, window.ViewLength);
        (Vector2 rowMin, Vector2 rowMax) = Assert.NotNull(panels.PlaceOfAnimationItem("curve:0"));
        Assert.True(rowMin.Y < before && rowMax.Y <= rowsBottom + 1f, $"scrolled from {before} to {rowMin.Y}, shown to {rowsBottom}");
        float rowY = (rowMin.Y + rowMax.Y) / 2f;
        (Vector2 eventsMin, Vector2 eventsMax) = Assert.NotNull(panels.PlaceOfAnimationItem("events-lane"));
        Assert.True(eventsMin.Y + 2f >= rowsTop, "the events' row in sight");

        // With Ctrl, the wheel zooms and scrolls nothing.
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), GuiInputProbe.Shortcut), -1f), []);
        Frame(gui, panels, GuiInputProbe.At(X(3f / 12f), rowY), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);
        Assert.True(window.ViewLength > shown, $"{window.ViewLength} after {shown}");
        Assert.Equal(rowMin.Y, Assert.NotNull(panels.PlaceOfAnimationItem("curve:0")).Min.Y);
        window.Fit();
        Settle(gui, panels);
        (left, width, start, length) = Assert.NotNull(panels.AnimationAxis);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), Key.ShiftLeft), [new KeyEvent(Key.ShiftLeft, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), Key.ShiftLeft), []);
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.Held(GuiInputProbe.At(X(3f / 12f), rowY), Key.ShiftLeft), -1f), []);
        Frame(gui, panels, GuiInputProbe.At(X(3f / 12f), rowY), [new KeyEvent(Key.ShiftLeft, false)]);
        Settle(gui, panels);
        Assert.Equal(shown, window.ViewLength);
        Assert.True(window.ViewStart > 0f, $"panned to {window.ViewStart}");
        Frame(gui, panels, GuiInputProbe.At(X(3f / 12f), rowY), [new KeyEvent(Key.F, true), new KeyEvent(Key.F, false)]);
        Settle(gui, panels);
        Assert.Equal(0f, window.ViewStart);

        // The key a frame in, clicked: picked, its time and value at the end of the row above the
        // lanes, which stay where they were; a value typed there moves it, and Ctrl+Z puts it back.
        Assert.Null(panels.PlaceOfAnimationItem("key-value"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("mark:curve:0:1"))));
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 1f / 12f)], window.Marks);
        Assert.Equal((0, 1), (window.Timeline.PickedCurve, window.Timeline.PickedKey));
        (Vector2 Min, Vector2 Max) keyValue = Assert.NotNull(panels.PlaceOfAnimationItem("key-value"));
        Assert.True(keyValue.Max.Y < Assert.NotNull(panels.PlaceOfAnimationItem("ruler")).Min.Y, "on the row above the lanes");
        Assert.Equal(rowY, Center(Assert.NotNull(panels.PlaceOfAnimationItem("mark:curve:0:1"))).Y);
        Assert.Null(panels.PlaceOfAnimationItem("curve-smooth"));
        ClickAt(gui, panels, Center(keyValue), GuiInputProbe.Shortcut);
        Type(gui, panels, "5");
        Press(gui, panels, Key.Enter);
        Assert.Equal(new CurveKey(1f / 12f, 5f), window.Document!.Curves[0].Keys[1]);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Assert.Equal(new CurveKey(1f / 12f, 3f), window.Document!.Curves[0].Keys[1]);
        Vector2 key = Center(Assert.NotNull(panels.PlaceOfAnimationItem("mark:curve:0:1")));
        DragTo(gui, panels, key, key + new Vector2(perFrame * 2.2f, 0f));
        Assert.Equal([new CurveKey(0f, 0f), new CurveKey(3f / 12f, 3f)], window.Document!.Curves[0].Keys);
        Assert.Equal(6, window.Frames.Count);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Assert.Equal([new CurveKey(0f, 0f), new CurveKey(1f / 12f, 3f)], window.Document!.Curves[0].Keys);

        // A rectangle from where there is nothing on the curve's row up over the Events row: the
        // event and the key; Delete takes them out, and Ctrl+Z puts them back.
        DragTo(gui, panels, new Vector2(X(1.5f / 12f), rowY), new Vector2(X(0.6f / 12f), eventsMin.Y + 3f));
        Assert.Equal(new HashSet<SheetMark> { new(MarkKind.Event, -1, 1f / 12f), new(MarkKind.Key, 0, 1f / 12f) }, window.Marks.ToHashSet());
        Press(gui, panels, Key.Delete);
        Assert.Empty(window.Document!.Events);
        Assert.Equal([new CurveKey(0f, 0f)], window.Document!.Curves[0].Keys);
        Assert.Equal(6, window.Frames.Count);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);
        Assert.Single(window.Document!.Events);
        Assert.Empty(window.Marks);

        // Picked again, copied, and pasted four frames in.
        DragTo(gui, panels, new Vector2(X(1.5f / 12f), rowY), new Vector2(X(0.6f / 12f), eventsMin.Y + 3f));
        Assert.Equal(2, window.Marks.Count);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        window.SeekFrame(4f / 12f);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.V);
        Assert.Equal([0f, 1f / 12f, 4f / 12f], window.Document!.Curves[0].Keys.Select(each => each.Time));
        Assert.Equal([1f / 12f, 4f / 12f], window.Document!.Events.Select(each => each.Time));
        Press(gui, panels, Key.Escape);
        Assert.Empty(window.Marks);

        // Its name picked, K keys it at the playhead; a double-click on its lane keys it there.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:curve:0"))));
        Assert.True(window.IsPicked(window.Rows.Single(row => row.Key == "curve:0")));
        window.SeekFrame(2f / 12f);
        Press(gui, panels, Key.K);
        Assert.Equal([0f, 1f / 12f, 2f / 12f, 4f / 12f], window.Document!.Curves[0].Keys.Select(each => each.Time));
        DoubleClickAt(gui, panels, new Vector2(X(5f / 12f), rowY));
        Assert.Equal(5f / 12f, window.Document!.Curves[0].Keys[^1].Time);

        // Its value at the playhead dragged: keyed there.
        window.SeekFrame(3f / 12f);
        Settle(gui, panels);
        Vector2 value = Center(Assert.NotNull(panels.PlaceOfAnimationItem("value:curve:0")));
        DragBy(gui, panels, value.X, value.Y, 40f);
        Settle(gui, panels);
        CurveKey keyed = Assert.Single(window.Document!.Curves[0].Keys, each => each.Time == 3f / 12f);
        Assert.True(keyed.Value > 3f, $"{keyed.Value}");

        // The Animator's row folded and opened; the curve taken off from its name's menu.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("fold:el:"))));
        Assert.Null(panels.PlaceOfAnimationItem("name:curve:0"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("fold:el:"))));
        Vector2 element = Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:el:")));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(element.X, element.Y), -2f), []);
        Settle(gui, panels);
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:curve:0"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("menu:remove-property"))));
        Assert.Empty(window.Document!.Curves);
        Assert.Null(panels.PlaceOfAnimationItem("name:curve:0"));
    }

    /// <summary>
    /// The Curves view with the pointer: Curves beside the clip list swaps the lanes for a graph of the
    /// curves; a key clicked is picked, dragged up moves its value and not its time, and its menu
    /// holds it; a rectangle picks the keys it covers; a double-click on the curve keys it there; the
    /// wheel zooms the values and F fits them again; Curves again brings the dopesheet back.
    /// </summary>
    [Fact]
    public void TheCurvesViewShapesKeysWithThePointer()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SpriteSlice[] slices =
        [
            new(0x0000_0000_0000_0011, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero),
            new(0x0000_0000_0000_0022, "silver", 38, 6, 20, 20, Vector2.Zero, Vector4.Zero),
        ];

        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices));
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        DraggedFrame[] coins = [new("sprites/coins.tga", slices[0]), new("sprites/coins.tga", slices[1])];
        Assert.True(editor.Animate(coins, null));
        editor.Refresh();
        editor.Show();
        editor.Refresh();
        editor.Show();
        var panels = new Panels(editor)
        {
            Overlay = new WorldOverlay(world),
            UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels),
        };
        Settle(gui, panels);
        panels.Show(Panels.AnimationPanel);
        Settle(gui, panels);

        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.DropFrames([.. coins, .. coins], 2f / 12f));
        window.Fit();
        window.Lanes.AddCurve("Footing.Plant");
        window.SeekFrame(1f / 12f);
        Assert.True(window.SetValues([(0, 3f)]));
        window.Lanes.AddCurve("Footing.Step");
        window.PickNone();
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curves-view"))));
        Assert.True(window.ShowsCurves);
        Assert.Equal([0, 1], window.CurvesShown);

        // The plant's row picked by its name, the names scrolled to it: its curve alone drawn, and
        // kept so as its keys are picked.
        Vector2 names = Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:sprite-lane")));
        Frame(gui, panels, GuiInputProbe.At(names.X, names.Y));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(names.X, names.Y), -3f), []);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:curve:0"))));
        Assert.Equal([0], window.CurvesShown);
        Assert.Null(panels.PlaceOfAnimationItem("curve-key:1:0"));
        (Vector2 graphMin, Vector2 graphMax) = Assert.NotNull(panels.PlaceOfAnimationItem("curves"));
        Assert.Null(panels.PlaceOfAnimationItem("sprite-lane"));
        Assert.NotNull(panels.PlaceOfAnimationItem("name:curve:0"));
        (float left, float width, float start, float length) = Assert.NotNull(panels.AnimationAxis);
        float X(float time) => left + ((time - start) / length * width);

        // The second key, clicked, then dragged up: higher, at the time it was; its menu holds it. Picked,
        // it is ringed in white, and the first, not picked, is not.
        Vector2 key = Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:1")));
        Click(gui, panels, key);
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 1f / 12f)], window.Marks);
        Assert.True(Ringed(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:1"))), "the picked key is not ringed in white");
        Assert.False(Ringed(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:0"))), "a key not picked is ringed in white");
        Assert.Equal([0], window.CurvesShown);
        DragTo(gui, panels, key, key - new Vector2(0f, 30f));
        CurveKey up = window.Document!.Curves[0].Keys[1];
        Assert.Equal(1f / 12f, up.Time);
        Assert.True(up.Value > 3.1f, $"{up.Value}");
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:1"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("ease:constant"))));
        Assert.Equal(KeyEase.Constant, window.Document!.Curves[0].Keys[1].Ease);

        // The first key, not picked, clicked: picked alone, the plant's row still saying what is drawn.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:0"))));
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 0f)], window.Marks);
        Assert.Equal([0], window.CurvesShown);

        // Made smooth by its menu, it has a handle on the side it goes on from: dragged, one slope set
        // both sides; Auto in its menu takes it off.
        Assert.Null(panels.PlaceOfAnimationItem("slope-out:0:0"));
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:0"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("ease:smooth"))));
        Assert.Null(panels.PlaceOfAnimationItem("slope-in:0:0"));
        Vector2 handle = Center(Assert.NotNull(panels.PlaceOfAnimationItem("slope-out:0:0")));
        DragTo(gui, panels, handle, handle + new Vector2(40f, 0f));
        CurveKey sloped = window.Document!.Curves[0].Keys[0];
        Assert.True(sloped.Out is { } leaving && leaving < window.Document.Curves[0].AutoSlope(0), $"{sloped.Out}");
        Assert.Equal(sloped.In, sloped.Out);
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:0"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("tangent:auto"))));
        Assert.Equal((null, null), (window.Document!.Curves[0].Keys[0].In, window.Document.Curves[0].Keys[0].Out));
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 0f)], window.Marks);

        // A rectangle over the graph picks both the plant's keys, and none of the curve not drawn.
        DragTo(gui, panels, graphMin + new Vector2(2f, 2f), graphMax - new Vector2(2f, 2f));
        Assert.Equal(2, window.Marks.Count);
        Assert.Equal([0], window.CurvesShown);

        // A double-click on the curve past its last key, where it holds that key's value: keyed there.
        Vector2 held = Center(Assert.NotNull(panels.PlaceOfAnimationItem("curve-key:0:1")));
        DoubleClickAt(gui, panels, new Vector2(X(3f / 12f), held.Y));
        Assert.Equal([0f, 1f / 12f, 3f / 12f], window.Document!.Curves[0].Keys.Select(each => each.Time));

        // The wheel zooms the values; F fits them again.
        Vector2 middle = (graphMin + graphMax) / 2f;
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(middle.X, middle.Y), 1f), []);
        Settle(gui, panels);
        Assert.NotNull(window.ValueView);
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y), [new KeyEvent(Key.F, true), new KeyEvent(Key.F, false)]);
        Settle(gui, panels);
        Assert.Null(window.ValueView);

        // Curves again: the dopesheet, its held key a square.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("curves-view"))));
        Assert.False(window.ShowsCurves);
        Assert.NotNull(panels.PlaceOfAnimationItem("sprite-lane"));
    }

    /// <summary>
    /// A sprite picked, its Animation window has Add Property in place of Curve, as a UI element's has;
    /// a value added is its row, named. What Add Property lists and keys is the window's own, tested
    /// with it.
    /// </summary>
    [Fact]
    public void ASpritesAnimationWindowHasAddProperty()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SpriteSlice[] slices = [new(0x0000_0000_0000_0011, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero)];
        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices));

        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        Assert.True(editor.Animate([new DraggedFrame("sprites/coins.tga", slices[0])], null));
        editor.Refresh();
        editor.Show();
        editor.Refresh();
        editor.Show();
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        var panels = new Panels(editor)
        {
            Overlay = new WorldOverlay(world),
            UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels),
        };
        Settle(gui, panels);
        panels.Show(Panels.AnimationPanel);
        Settle(gui, panels);
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.Equal("sprites/coins.anim", window.Clip?.Path);
        Assert.NotNull(panels.PlaceOfAnimationItem("ruler"));
        Assert.Null(panels.PlaceOfAnimationItem("add-curve"));
        Assert.NotNull(panels.PlaceOfAnimationItem("add-property"));

        // A property's curves on the clip are its row, named, with its parts folded under it.
        window.AddProperty(Assert.Single(window.Animated), window.PropertiesOf(window.Animated[0])[0]);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfAnimationItem("name:prop::Position"));
    }

    /// <summary>
    /// A 3D object's Rotation row's menu keys its turn as Quaternion: the row is then its track of
    /// orientations, folded over its angles, one typed keying the rotation at the playhead; Euler
    /// Angles makes it the three curves again.
    /// </summary>
    [Fact]
    public void ARotationRowsMenuKeysItsTurnAsQuaternionsOrAngles()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        editor.Refresh();
        editor.Show();
        AnimationWindowViewModel window = editor.AnimationWindow;
        Assert.True(window.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            editor.Refresh();
            editor.Show();
        }

        var panels = new Panels(editor)
        {
            Overlay = new WorldOverlay(world),
            UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels),
        };
        Settle(gui, panels);
        panels.Show(Panels.AnimationPanel);
        Settle(gui, panels);
        UiAnimated self = Assert.Single(window.Animated);
        window.AddProperty(self, window.PropertiesOf(self).Single(property => property.Name == "Rotation"));
        Settle(gui, panels);
        Assert.Equal(3, window.Document!.Curves.Count);

        // The rows scrolled, so the Rotation row is on screen.
        Vector2 element = Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:el:")));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(element.X, element.Y), -3f), []);
        Settle(gui, panels);
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:prop::Rotation"))));
        Assert.NotNull(panels.PlaceOfAnimationItem("menu:euler-angles"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("menu:quaternion"))));
        Assert.Empty(window.Document!.Curves);
        Assert.Single(window.Document.Orientations);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfAnimationItem("name:prop::Rotation"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("fold:orient:0"))));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(element.X, element.Y), -3f), []);
        window.SeekFrame(3f / 12f);
        Settle(gui, panels);
        ClickAt(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("value:orient:0:1"))), GuiInputProbe.Shortcut);
        Type(gui, panels, "40");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        ClipOrientation track = Assert.Single(window.Document!.Orientations);
        Assert.Equal([0f, 3f / 12f], track.Keys.Select(key => key.Time));
        Assert.Equal(40f, window.AngleOf(window.Rows.Single(row => row.Key == "orient:0:1")), 2);

        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("name:orient:0"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfAnimationItem("menu:euler-angles"))));
        Assert.Empty(window.Document!.Orientations);
        Assert.Equal([0f, 40f], window.Document.Curves.Single(curve => curve.Field == "Transform.rotation.y").Keys.Select(key => MathF.Round(key.Value, 2)));
    }

    /// <summary>
    /// Whether the last frame drew white on the edge of a key's place, as far from its middle as the
    /// key reaches: a picked key's ring in the Curves view, not what is drawn inside the key.
    /// </summary>
    private static bool Ringed((Vector2 Min, Vector2 Max) place)
    {
        uint white = ImGui.ColorConvertFloat4ToU32(Vector4.One);
        Vector2 middle = (place.Min + place.Max) / 2f;
        float half = (place.Max.X - place.Min.X) / 2f;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdListsCount; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                Vector2 at = vertices[vertex].pos;
                float far = MathF.Abs(at.X - middle.X) + MathF.Abs(at.Y - middle.Y);
                if (vertices[vertex].col == white && far >= half - 0.5f && far <= half + 3f)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
