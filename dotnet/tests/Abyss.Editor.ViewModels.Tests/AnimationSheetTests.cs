using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Animation window's dopesheet over a clip: its rows, element by element, a property's parts
/// folded under it; what each row's diamonds are; and what moving, copying, pasting, keying and
/// taking out what is picked does to the clip. And what the Inspector shows of an element while a
/// clip is held on the canvas.
/// </summary>
public sealed class AnimationSheetTests
{
    /// <summary>
    /// A clip of frames at 12 a second, an event and a marker; the panel's background (four parts)
    /// and width, the Animator's own Footing.Plant, and the title's text alpha alone.
    /// </summary>
    private static AnimationClipDocument Clip()
    {
        var clip = new AnimationClipDocument { Samples = 12f };
        clip.Frames.AddRange([new ClipFrame(0f, "a.png", AssetGuid.None, null), new ClipFrame(2f / 12f, "b.png", AssetGuid.None, null)]);
        clip.Events.Add(new ClipEvent(1f / 12f, "Footstep", "{}"));
        clip.Markers.Add(new ClipMarker(3f / 12f, "Down"));
        foreach (string part in new[] { "r", "g", "b", "a" })
        {
            clip.Curves.Add(new ClipCurve($"BackgroundColor.{part}", false, [new CurveKey(0f, 1f), new CurveKey(4f / 12f, 0f)]) { Path = "Panel" });
        }

        clip.Curves.Add(new ClipCurve("Node.width", false, [new CurveKey(0f, 100f), new CurveKey(2f / 12f, 150f)]) { Path = "Panel", Unit = LengthUnit.Percent });
        clip.Curves.Add(new ClipCurve("Footing.Plant", true, [new CurveKey(1f / 12f, 1f)]));
        clip.Curves.Add(new ClipCurve("TextColor.a", false, [new CurveKey(0f, 1f)]) { Path = "Menu/Title" });
        return clip;
    }

    private static readonly HashSet<string> Nothing = [];

    /// <summary>
    /// Every key first, the sprite's frames where asked, events and markers; then each element in the
    /// order the clip first names it - the Animator by its own name - each UI property a row, a color
    /// folded over its four parts, a part alone named by its property, any other field its own row.
    /// An element folds; a color opens.
    /// </summary>
    [Fact]
    public void TheRowsAreTheElementsThenTheirPropertiesAndParts()
    {
        AnimationClipDocument clip = Clip();
        IReadOnlyList<SheetRow> rows = AnimationSheet.Rows(clip, "Menu", sprite: true, Nothing);
        Assert.Equal(
            ["summary", "sprite-lane", "events-lane", "markers-lane", "el:Panel", "prop:Panel:Background Color", "curve:4", "el:", "curve:5", "el:Menu/Title", "curve:6"],
            rows.Select(row => row.Key));
        Assert.Equal(["Every key", "Sprite.Image", "Events", "Sync", "Panel", "Background Color", "Width", "Menu", "Footing.Plant", "Title", "Text Color a"], rows.Select(row => row.Label));
        Assert.Equal([0, 0, 0, 0, 0, 1, 1, 0, 1, 0, 1], rows.Select(row => row.Depth));
        Assert.Equal(Enumerable.Range(0, 7), rows[0].Curves);
        Assert.Equal([0, 1, 2, 3, 4], rows[4].Curves);
        Assert.Equal((true, true, false), (rows[5].Foldable, rows[5].Folded, rows[5].IsCurve));
        Assert.Equal((false, true), (rows[6].Foldable, rows[6].IsCurve));
        Assert.Equal(("Panel", "Width"), (rows[6].Path, rows[6].Property?.Name));
        Assert.Null(rows[8].Property);
        Assert.False(rows[4].Folded);

        Assert.DoesNotContain(AnimationSheet.Rows(clip, "Menu", sprite: false, Nothing), row => row.Kind == SheetRowKind.Sprite);

        IReadOnlyList<SheetRow> opened = AnimationSheet.Rows(clip, "Menu", sprite: false, new HashSet<string> { "prop:Panel:Background Color" });
        SheetRow color = Assert.Single(opened, row => row.Key == "prop:Panel:Background Color");
        Assert.False(color.Folded);
        Assert.Equal(
            [("curve:0", "r", 2), ("curve:1", "g", 2), ("curve:2", "b", 2), ("curve:3", "a", 2)],
            opened.Where(row => row.Kind == SheetRowKind.Part).Select(row => (row.Key, row.Label, row.Depth)));

        IReadOnlyList<SheetRow> folded = AnimationSheet.Rows(clip, "Menu", sprite: false, new HashSet<string> { "el:Panel" });
        Assert.True(Assert.Single(folded, row => row.Key == "el:Panel").Folded);
        Assert.DoesNotContain(folded, row => row.Path == "Panel" && row.Kind != SheetRowKind.Element);
        Assert.Equal(rows[0], AnimationSheet.Rows(clip, "Menu", sprite: true, Nothing)[0]);
    }

    /// <summary>
    /// A row's diamonds are its keys, frames, events or markers; every key's are all of them; one
    /// diamond for each sample they are at, and what is on a sample or between two times picked.
    /// </summary>
    [Fact]
    public void ARowsDiamondsAreWhatItHasAtEachSample()
    {
        AnimationClipDocument clip = Clip();
        IReadOnlyList<SheetRow> rows = AnimationSheet.Rows(clip, "Menu", sprite: true, Nothing);
        Assert.Equal(16, AnimationSheet.MarksOf(clip, rows[0]).Count);
        Assert.Equal(16, AnimationSheet.Everything(clip).Count);
        Assert.Equal([new SheetMark(MarkKind.Frame, -1, 0f), new SheetMark(MarkKind.Frame, -1, 2f / 12f)], AnimationSheet.MarksOf(clip, rows[1]));
        Assert.Equal([new SheetMark(MarkKind.Event, -1, 1f / 12f)], AnimationSheet.MarksOf(clip, rows[2]));
        Assert.Equal([new SheetMark(MarkKind.Marker, -1, 3f / 12f)], AnimationSheet.MarksOf(clip, rows[3]));
        Assert.Equal([0f, 2f / 12f, 4f / 12f], AnimationSheet.TimesOf(clip, rows[4]));
        Assert.Equal([0f, 1f / 12f, 2f / 12f, 3f / 12f, 4f / 12f], AnimationSheet.TimesOf(clip, rows[0]));

        // Each diamond what the row has on its sample, in the order the row lists it.
        foreach (SheetRow row in rows)
        {
            Assert.Equal(
                AnimationSheet.MarksOf(clip, row).GroupBy(mark => AnimationSheet.Sample(mark.Time, 12f)).OrderBy(group => group.Key).Select(group => (group.Key, group.First().Time, group.ToList())),
                AnimationSheet.DiamondsOf(clip, row).Select(diamond => (diamond.Sample, diamond.Time, diamond.Marks.ToList())));
        }

        // Every key's diamond at the start: the frame and the four keys of the color, the width and the title's.
        IReadOnlyList<SheetMark> start = AnimationSheet.At(clip, rows[0], 0.4f / 12f);
        Assert.Equal(7, start.Count);
        Assert.Contains(new SheetMark(MarkKind.Frame, -1, 0f), start);
        Assert.Equal(4, AnimationSheet.At(clip, rows[5], 0f).Count);
        Assert.Empty(AnimationSheet.At(clip, rows[5], 1f / 12f));

        Assert.Equal([new SheetMark(MarkKind.Key, 4, 2f / 12f)], AnimationSheet.Between(clip, rows[6], 3f / 12f, 1f / 12f));
        Assert.Equal(2, AnimationSheet.Between(clip, rows[6], 0f, 2f / 12f).Count);
        Assert.Empty(AnimationSheet.Between(clip, rows[6], 0.01f, 0.16f));
        Assert.Equal(
            [new SheetMark(MarkKind.Event, -1, 1f / 12f), new SheetMark(MarkKind.Marker, -1, 3f / 12f)],
            new[] { rows[2], rows[3] }.SelectMany(row => AnimationSheet.Between(clip, row, 0f, 3f / 12f)));
    }

    /// <summary>
    /// What is picked moves along by whole samples, none of it before the start: a key replacing its
    /// curve's key where it lands and no other's, a frame a frame there, events and markers kept
    /// beside what they land on; copied, it is left where it was too. What it would replace is said
    /// before it moves.
    /// </summary>
    [Fact]
    public void WhatIsPickedMovesAlongReplacingWhatItLandsOn()
    {
        AnimationClipDocument clip = Clip();
        SheetMark widthStart = new(MarkKind.Key, 4, 0f);
        SheetMark firstFrame = new(MarkKind.Frame, -1, 0f);
        SheetMark plant = new(MarkKind.Key, 5, 1f / 12f);
        SheetMark step = new(MarkKind.Event, -1, 1f / 12f);
        SheetMark down = new(MarkKind.Marker, -1, 3f / 12f);
        SheetMark[] picked = [widthStart, firstFrame, plant, step, down];

        Assert.Equal(0, AnimationSheet.Movable(picked, -3, 12f));
        Assert.Equal(-1, AnimationSheet.Movable([plant, down], -3, 12f));
        Assert.Equal(2, AnimationSheet.Movable(picked, 2, 12f));
        Assert.Equal(0, AnimationSheet.Movable([], 2, 12f));
        Assert.Equal(3f / 12f, AnimationSheet.Moved(1.1f / 12f, 2, 12f), 5);

        Assert.Equal(
            new HashSet<SheetMark> { new(MarkKind.Key, 4, 2f / 12f), new(MarkKind.Frame, -1, 2f / 12f) },
            AnimationSheet.Replaced(clip, picked, 2, copy: false));
        Assert.Empty(AnimationSheet.Replaced(clip, picked, -2, copy: false));
        // Both frames picked: the second, moving on itself, is replaced by the first only where it is copied, staying.
        SheetMark[] frames = [firstFrame, new SheetMark(MarkKind.Frame, -1, 2f / 12f)];
        Assert.Empty(AnimationSheet.Replaced(clip, frames, 2, copy: false));
        Assert.Equal(new HashSet<SheetMark> { frames[1] }, AnimationSheet.Replaced(clip, frames, 2, copy: true));

        IReadOnlyList<SheetMark> landed = AnimationSheet.Move(clip, picked, 2, copy: false);
        Assert.Equal(5, landed.Count);
        Assert.Contains(new SheetMark(MarkKind.Key, 4, 2f / 12f), landed);
        Assert.Equal([new CurveKey(2f / 12f, 100f)], clip.Curves[4].Keys);
        Assert.Equal([new CurveKey(3f / 12f, 1f)], clip.Curves[5].Keys);
        Assert.Equal([new CurveKey(0f, 1f), new CurveKey(4f / 12f, 0f)], clip.Curves[0].Keys);
        Assert.Equal([(2f / 12f, "a.png")], clip.Frames.Select(frame => (frame.Time, frame.Image)));
        Assert.Equal([3f / 12f], clip.Events.Select(placed => placed.Time));
        Assert.Equal([5f / 12f], clip.Markers.Select(marker => marker.Time));

        // Copied: the copy where it lands, the first where it was.
        clip = Clip();
        landed = AnimationSheet.Move(clip, [widthStart, step], 1, copy: true);
        Assert.Equal([new CurveKey(0f, 100f), new CurveKey(1f / 12f, 100f), new CurveKey(2f / 12f, 150f)], clip.Curves[4].Keys);
        Assert.Equal([1f / 12f, 2f / 12f], clip.Events.Select(placed => placed.Time));
        Assert.Equal([new SheetMark(MarkKind.Key, 4, 1f / 12f), new SheetMark(MarkKind.Event, -1, 2f / 12f)], landed);

        // Not at all: as it was.
        clip = Clip();
        string before = clip.Text();
        Assert.Equal([widthStart], AnimationSheet.Move(clip, [widthStart], -4, copy: false));
        Assert.Equal(before, clip.Text());
    }

    /// <summary>
    /// What is picked taken off, a curve with it once its last key goes; copied and pasted from a
    /// time on, as far apart as it was, onto the same element's same field, made where the clip has
    /// none; keyed at a time on the sample it is nearest, at the value the curve has there.
    /// </summary>
    [Fact]
    public void WhatIsPickedIsTakenOffCopiedPastedAndKeyed()
    {
        AnimationClipDocument clip = Clip();
        AnimationSheet.Remove(clip, [new SheetMark(MarkKind.Key, 5, 1f / 12f), new SheetMark(MarkKind.Key, 4, 0f), new SheetMark(MarkKind.Frame, -1, 0f), new SheetMark(MarkKind.Event, -1, 1f / 12f), new SheetMark(MarkKind.Marker, -1, 3f / 12f)]);
        Assert.Equal(6, clip.Curves.Count);
        Assert.DoesNotContain(clip.Curves, curve => curve.Field == "Footing.Plant");
        Assert.Equal([new CurveKey(2f / 12f, 150f)], clip.Curves.Single(curve => curve.Field == "Node.width").Keys);
        Assert.Single(clip.Frames);
        Assert.Empty(clip.Events);
        Assert.Empty(clip.Markers);

        clip = Clip();
        SheetClipboard copied = AnimationSheet.Copy(clip, [new SheetMark(MarkKind.Key, 4, 2f / 12f), new SheetMark(MarkKind.Key, 4, 0f), new SheetMark(MarkKind.Frame, -1, 2f / 12f), new SheetMark(MarkKind.Event, -1, 1f / 12f), new SheetMark(MarkKind.Marker, -1, 3f / 12f)]);
        Assert.Equal([0f, 1f / 12f, 2f / 12f, 2f / 12f, 3f / 12f], copied.Items.Select(item => item.After));
        Assert.Equal([MarkKind.Key, MarkKind.Event, MarkKind.Key, MarkKind.Frame, MarkKind.Marker], copied.Items.Select(item => item.Kind));
        Assert.Empty(AnimationSheet.Copy(clip, []).Items);

        // Onto another clip, from a second in, at its own samples: the width made, as it was.
        var other = new AnimationClipDocument { Samples = 12f };
        IReadOnlyList<SheetMark> pasted = AnimationSheet.Paste(other, copied, 1f);
        ClipCurve width = Assert.Single(other.Curves);
        Assert.Equal(("Panel", "Node.width", LengthUnit.Percent), (width.Path, width.Field, width.Unit));
        Assert.Equal([new CurveKey(1f, 100f), new CurveKey(14f / 12f, 150f)], width.Keys);
        Assert.Equal([14f / 12f], other.Frames.Select(frame => frame.Time));
        Assert.Equal([("Footstep", 13f / 12f)], other.Events.Select(placed => (placed.Type, placed.Time)));
        Assert.Equal([("Down", 15f / 12f)], other.Markers.Select(marker => (marker.Name, marker.Time)));
        Assert.Equal(5, pasted.Count);

        // Again, a sample on: onto the keys there, replacing what is on their samples; and from a
        // second, the frame landing on one.
        AnimationSheet.Paste(other, copied, 14f / 12f);
        Assert.Equal([new CurveKey(1f, 100f), new CurveKey(14f / 12f, 100f), new CurveKey(16f / 12f, 150f)], other.Curves[0].Keys);
        Assert.Equal([14f / 12f, 16f / 12f], other.Frames.Select(frame => frame.Time));
        AnimationSheet.Paste(other, copied, 12f / 12f);
        Assert.Equal([14f / 12f, 16f / 12f], other.Frames.Select(frame => frame.Time));

        // Keyed half way along the color's red, on the sample nearest: its value there, its shape kept.
        clip = Clip();
        IReadOnlyList<SheetMark> keyed = AnimationSheet.Key(clip, [0, 0, 9, -1], 2.2f / 12f);
        Assert.Equal([new SheetMark(MarkKind.Key, 0, 2f / 12f)], keyed);
        Assert.Equal([new CurveKey(0f, 1f), new CurveKey(2f / 12f, 0.5f), new CurveKey(4f / 12f, 0f)], clip.Curves[0].Keys);
        Assert.Equal(
            [new CurveKey(0f, 1f), new CurveKey(0.9f / 12f, 7f)],
            AnimationSheet.WithKey(new ClipCurve("x", false, [new CurveKey(0f, 1f), new CurveKey(1.2f / 12f, 2f)]), 0.9f / 12f, 7f, 12f).Keys);
    }

    /// <summary>
    /// How a key goes on is set on what is picked of the keys, said where they all go on alike as
    /// their curves have them, kept as its value is keyed again, carried by a copy and moved up and
    /// down with a key.
    /// </summary>
    [Fact]
    public void AKeysEaseIsSetKeptAndCarried()
    {
        AnimationClipDocument clip = Clip();
        SheetMark start = new(MarkKind.Key, 4, 0f);
        SheetMark later = new(MarkKind.Key, 4, 2f / 12f);
        AnimationSheet.SetEase(clip, [start, new SheetMark(MarkKind.Frame, -1, 0f)], KeyEase.Constant);
        Assert.Equal([KeyEase.Constant, KeyEase.Curve], clip.Curves[4].Keys.Select(key => key.Ease));
        Assert.Equal(KeyEase.Constant, AnimationSheet.EaseOf(clip, [start]));
        Assert.Equal(KeyEase.Linear, AnimationSheet.EaseOf(clip, [later]));
        Assert.Equal(KeyEase.Smooth, AnimationSheet.EaseOf(clip, [new SheetMark(MarkKind.Key, 5, 1f / 12f)]));
        Assert.Null(AnimationSheet.EaseOf(clip, [start, later]));
        Assert.Null(AnimationSheet.EaseOf(clip, [new SheetMark(MarkKind.Frame, -1, 0f)]));

        // A diamond is held where every key on it holds its value: the width's first, not the panel's
        // there, beside the color's keys that go on; every key held, every diamond of keys alone, but
        // none with a frame, an event or a marker on it.
        IReadOnlyList<SheetRow> rows = AnimationSheet.Rows(clip, "Menu", sprite: true, Nothing);
        Assert.Equal([true, false], AnimationSheet.DiamondsOf(clip, rows.Single(row => row.Key == "curve:4")).Select(diamond => diamond.Held));
        Assert.Equal([false, false, false], AnimationSheet.DiamondsOf(clip, rows.Single(row => row.Key == "el:Panel")).Select(diamond => diamond.Held));
        AnimationClipDocument held = Clip();
        AnimationSheet.SetEase(held, [.. AnimationSheet.Everything(held)], KeyEase.Constant);
        Assert.Equal(KeyEase.Constant, AnimationSheet.EaseOf(held, AnimationSheet.Everything(held)));
        Assert.Equal([true, true, true], AnimationSheet.DiamondsOf(held, rows.Single(row => row.Key == "el:Panel")).Select(diamond => diamond.Held));
        Assert.Equal([false, false, false, false, true], AnimationSheet.DiamondsOf(held, rows[0]).Select(diamond => diamond.Held));

        Assert.Equal(KeyEase.Constant, AnimationSheet.WithKey(clip.Curves[4], 0.2f / 12f, 50f, 12f).Keys[0].Ease);
        Assert.Equal(KeyEase.Linear, AnimationSheet.WithKey(clip.Curves[4], 0f, 50f, 12f, KeyEase.Linear).Keys[0].Ease);
        Assert.Equal(KeyEase.Curve, AnimationSheet.WithKey(clip.Curves[4], 1f / 12f, 50f, 12f).Keys[1].Ease);
        AnimationSheet.Key(clip, [4], 0f);
        Assert.Equal(KeyEase.Constant, clip.Curves[4].Keys[0].Ease);

        var other = new AnimationClipDocument { Samples = 12f };
        AnimationSheet.Paste(other, AnimationSheet.Copy(clip, [start]), 0f);
        Assert.Equal(KeyEase.Constant, other.Curves[0].Keys[0].Ease);
        AnimationSheet.Paste(other, AnimationSheet.Copy(clip, [start]), 1f);
        Assert.Equal([KeyEase.Constant, KeyEase.Constant], other.Curves[0].Keys.Select(key => key.Ease));

        IReadOnlyList<SheetMark> landed = AnimationSheet.Move(clip, [later], 1, false, 10f);
        Assert.Equal([new SheetMark(MarkKind.Key, 4, 3f / 12f)], landed);
        Assert.Equal(new CurveKey(3f / 12f, 160f), clip.Curves[4].Keys[1]);
        AnimationSheet.Move(clip, [new SheetMark(MarkKind.Key, 4, 3f / 12f)], 0, false, -60f);
        Assert.Equal(100f, clip.Curves[4].Keys[1].Value);
    }

    /// <summary>
    /// How a key's slopes are set, on what is picked of the keys: Flat levels the curve through it,
    /// Free sets the slope it had, Broken each side's own, Auto takes them off; said where the keys
    /// all have them alike. A handle dragged sets both slopes of a key not Broken, one side of one
    /// that is. Kept as a key's value is keyed again, carried by a copy and moved with a key.
    /// </summary>
    [Fact]
    public void AKeysSlopesAreSetKeptAndCarried()
    {
        var clip = new AnimationClipDocument { Samples = 12f };
        clip.Curves.Add(new ClipCurve("Footing.Plant", true, [new CurveKey(0f, 0f), new CurveKey(1f / 12f, 1f), new CurveKey(3f / 12f, -1f)]));
        SheetMark middle = new(MarkKind.Key, 0, 1f / 12f);
        SheetMark start = new(MarkKind.Key, 0, 0f);
        Assert.Equal(KeyTangent.Auto, AnimationSheet.TangentOf(clip, [middle]));
        float auto = clip.Curves[0].AutoSlope(1);
        Assert.Equal(-4f, auto, 5);

        AnimationSheet.SetTangent(clip, [middle, new SheetMark(MarkKind.Frame, -1, 0f)], KeyTangent.Flat);
        Assert.Equal<(float?, float?)>((0f, 0f), (clip.Curves[0].Keys[1].In, clip.Curves[0].Keys[1].Out));
        Assert.Equal(KeyTangent.Flat, AnimationSheet.TangentOf(clip, [middle]));
        Assert.Null(AnimationSheet.TangentOf(clip, [middle, start]));
        Assert.Null(AnimationSheet.TangentOf(clip, [new SheetMark(MarkKind.Frame, -1, 0f)]));

        AnimationSheet.SetTangent(clip, [middle], KeyTangent.Auto);
        Assert.Equal(new CurveKey(1f / 12f, 1f), clip.Curves[0].Keys[1]);
        float before = clip.Curves[0].Sample(2f / 12f);
        AnimationSheet.SetTangent(clip, [middle], KeyTangent.Free);
        Assert.Equal(KeyTangent.Free, AnimationSheet.TangentOf(clip, [middle]));
        Assert.Equal((auto, auto), (clip.Curves[0].Keys[1].In!.Value, clip.Curves[0].Keys[1].Out!.Value));
        Assert.Equal(before, clip.Curves[0].Sample(2f / 12f), 5);

        AnimationSheet.SetSlope(clip, middle, coming: true, 3f);
        Assert.Equal<(float?, float?)>((3f, 3f), (clip.Curves[0].Keys[1].In, clip.Curves[0].Keys[1].Out));
        AnimationSheet.SetTangent(clip, [middle], KeyTangent.Broken);
        AnimationSheet.SetSlope(clip, middle, coming: false, -2f);
        Assert.Equal<(float?, float?, bool)>((3f, -2f, true), (clip.Curves[0].Keys[1].In, clip.Curves[0].Keys[1].Out, clip.Curves[0].Keys[1].Broken));
        Assert.Equal(KeyTangent.Broken, AnimationSheet.TangentOf(clip, [middle]));
        AnimationSheet.SetSlope(clip, middle, coming: false, float.NaN);
        Assert.Equal(-2f, clip.Curves[0].Keys[1].Out);

        CurveKey shaped = clip.Curves[0].Keys[1];
        Assert.Equal(shaped with { Value = 5f }, AnimationSheet.WithKey(clip.Curves[0], 1f / 12f, 5f, 12f).Keys[1]);
        var other = new AnimationClipDocument { Samples = 12f };
        AnimationSheet.Paste(other, AnimationSheet.Copy(clip, [middle]), 1f);
        Assert.Equal(shaped with { Time = 1f }, Assert.Single(other.Curves[0].Keys));
        AnimationSheet.Move(clip, [middle], 1, false, 1f);
        Assert.Equal(shaped with { Time = 2f / 12f, Value = 2f }, clip.Curves[0].Keys[1]);
    }

    /// <summary>
    /// What the Inspector shows of an element while a clip is held on the canvas: each length, color,
    /// scale and turn the clip writes at the playhead, in the curve's unit and the color's other parts
    /// kept, a border's sides by their own curves before the one all share; each so shown named for the
    /// Inspector to tint, and anything the clip does not write as it was.
    /// </summary>
    [Fact]
    public void AnElementIsShownAsTheClipHasIt()
    {
        static ComponentChoice Choice(string path) => new(path, []);
        var node = new ComponentSnapshot(new ComponentId(1), "Node", 0, true, true, [], Choices:
        [
            new ChoiceSnapshot(Choice("width"), """{"Px":100.0}"""),
            new ChoiceSnapshot(Choice("height"), """{"Px":40.0}"""),
            new ChoiceSnapshot(Choice("display"), "\"Flex\""),
        ]);
        var values = new Dictionary<string, (float Value, LengthUnit Unit)>
        {
            ["Node.width"] = (50f, LengthUnit.Percent),
            ["BackgroundColor.g"] = (0.5f, LengthUnit.Px),
            ["BorderColor.r"] = (0.25f, LengthUnit.Px),
            ["BorderColor.top.r"] = (0.75f, LengthUnit.Px),
            ["UiTransform.scale.y"] = (2f, LengthUnit.Px),
            ["UiTransform.rotation"] = (90f, LengthUnit.Px),
            ["UiTransform.translation.x"] = (12f, LengthUnit.Vw),
        };

        (ComponentSnapshot shown, IReadOnlyList<string> animated) = UiAnimation.Shown(node, values);
        Assert.Equal(["Node/width"], animated);
        Assert.Equal(UiLength.Read("""{"Percent":50}"""), UiLength.Read(shown.Choices![0].Value));
        Assert.Equal(node.Choices![1], shown.Choices[1]);
        Assert.Equal(node.Choices[2], shown.Choices[2]);

        var background = new ComponentSnapshot(new ComponentId(2), "BackgroundColor", 0, true, true, [], Choices:
            [new ChoiceSnapshot(Choice("0"), """{"Srgba":{"red":1.0,"green":0.0,"blue":0.0,"alpha":0.5}}""")]);
        (shown, animated) = UiAnimation.Shown(background, values);
        Assert.Equal(["BackgroundColor/0"], animated);
        Assert.Equal("""{"Srgba":{"red":1,"green":0.5,"blue":0,"alpha":0.5}}""", shown.Choices![0].Value);

        var border = new ComponentSnapshot(new ComponentId(3), "BorderColor", 0, true, true, [], Choices:
        [
            new ChoiceSnapshot(Choice("top"), """{"Srgba":{"red":0.0,"green":0.0,"blue":0.0,"alpha":1.0}}"""),
            new ChoiceSnapshot(Choice("left"), null),
        ]);
        (shown, animated) = UiAnimation.Shown(border, values);
        Assert.Equal(["BorderColor/top", "BorderColor/left"], animated);
        Assert.Equal("""{"Srgba":{"red":0.75,"green":0,"blue":0,"alpha":1}}""", shown.Choices![0].Value);
        Assert.Equal("""{"Srgba":{"red":0.25,"green":1,"blue":1,"alpha":1}}""", shown.Choices[1].Value);

        var transform = new ComponentSnapshot(new ComponentId(4), "UiTransform", 0, true, true,
        [
            new FieldSnapshot("scale.x", 0, FieldKind.F32, [FieldValue.Of(1.0)]),
            new FieldSnapshot("scale.y", 4, FieldKind.F32, [FieldValue.Of(1.0)]),
            new FieldSnapshot("rotation.cos", 8, FieldKind.F32, [FieldValue.Of(1.0)]),
            new FieldSnapshot("rotation.sin", 12, FieldKind.F32, [FieldValue.Of(0.0)]),
            new FieldSnapshot("other.x", 16, FieldKind.F32, [FieldValue.Of(3.0)]),
        ], Choices: [new ChoiceSnapshot(Choice("translation.x"), """{"Px":0.0}"""), new ChoiceSnapshot(Choice("translation.y"), """{"Px":5.0}""")]);
        (shown, animated) = UiAnimation.Shown(transform, values);
        Assert.Equal(["UiTransform/translation.x", "UiTransform/scale", "UiTransform/rotation"], animated);
        Assert.Equal(new UiLength(UiUnit.Vw, 12f), UiLength.Read(shown.Choices![0].Value));
        Assert.Equal("""{"Px":5.0}""", shown.Choices[1].Value);
        Assert.Same(transform.Fields[0], shown.Fields[0]);
        Assert.Equal([2.0], shown.Fields[1].Values.Select(value => value.Number));
        Assert.Equal(0.0, shown.Fields[2].Values.Single().Number, 5);
        Assert.Equal(1.0, shown.Fields[3].Values.Single().Number, 5);
        Assert.Same(transform.Fields[4], shown.Fields[4]);

        var text = new ComponentSnapshot(new ComponentId(5), "TextColor", 0, true, true, [], Choices: [new ChoiceSnapshot(Choice("0"), """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}""")]);
        (shown, animated) = UiAnimation.Shown(text, values);
        Assert.Empty(animated);
        Assert.Same(text, shown);
    }

    /// <summary>
    /// An orientation key copied from a game's turn is pasted onto that turn's track, never onto a
    /// transform's rotation at the same path; onto a clip with no track of the turn, it makes one of it.
    /// </summary>
    [Fact]
    public void AGamesTurnIsPastedOntoItsOwnTrack()
    {
        var quarter = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, MathF.PI / 2f);
        var clip = new AnimationClipDocument { Samples = 12f };
        clip.Orientations.Add(new ClipOrientation(false, [new OrientationKey(0f, System.Numerics.Quaternion.Identity)]));
        clip.Orientations.Add(new ClipOrientation(false, [new OrientationKey(0f, quarter)]) { Field = "Acme.Game.Gait.Aim" });

        SheetClipboard copied = AnimationSheet.Copy(clip, [new SheetMark(MarkKind.Orientation, 1, 0f)]);
        AnimationSheet.Paste(clip, copied, 1f);
        Assert.Equal([1, 2], clip.Orientations.Select(track => track.Keys.Count));
        Assert.Equal(quarter, clip.Orientations[1].Keys[1].Rotation);

        var other = new AnimationClipDocument { Samples = 12f };
        other.Orientations.Add(new ClipOrientation(false, [new OrientationKey(0f, System.Numerics.Quaternion.Identity)]));
        AnimationSheet.Paste(other, copied, 0f);
        Assert.Equal([null, "Acme.Game.Gait.Aim"], other.Orientations.Select(track => track.Field));
    }
}
