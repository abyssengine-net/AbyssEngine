using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a drag on the canvas of a UI document open on its own does to its elements: one placed by
/// its insets moved by them, one sized by its edges, one in its parent's flow carried among what is
/// in it or into another; and text typed where it is drawn.
/// </summary>
public sealed class UiCanvasEditTests
{
    /// <summary>The screen the canvas is laid out as, in its pixels.</summary>
    private static readonly Vector2 Screen = new(1000f, 1000f);

    private static string Px(float value) => new UiLength(UiUnit.Px, value).Json;

    /// <summary>A length is read as the engine writes one and written so, measured in the document's pixels, and made again of as many of them in what it was measured in.</summary>
    [Fact]
    public void ALengthIsReadAndWrittenAsTheEngineWritesIt()
    {
        Assert.Equal(UiLength.Auto, UiLength.Read("\"Auto\""));
        Assert.Equal(new UiLength(UiUnit.Px, 12f), UiLength.Read("{\"Px\":12.0}"));
        Assert.Equal(new UiLength(UiUnit.Percent, 50f), UiLength.Read("{ \"Percent\": 50 }"));
        Assert.Equal(new UiLength(UiUnit.VMax, 2.5f), UiLength.Read("{\"VMax\":2.5}"));
        Assert.Null(UiLength.Read("{\"Rem\":1.0}"));
        Assert.Null(UiLength.Read("{\"Px\":1.0,\"Vw\":2.0}"));
        Assert.Null(UiLength.Read("{\"Px\":\"wide\"}"));
        Assert.Null(UiLength.Read("\"Wide\""));
        Assert.Null(UiLength.Read("12"));
        Assert.Null(UiLength.Read("{"));
        Assert.Null(UiLength.Read(null));

        Assert.Equal("{\"Px\":12.5}", new UiLength(UiUnit.Px, 12.5f).Json);
        Assert.Equal("{\"Percent\":40}", new UiLength(UiUnit.Percent, 40f).Json);
        Assert.Equal("\"Auto\"", UiLength.Auto.Json);

        var screen = new Vector2(400f, 200f);
        Assert.Equal(12f, new UiLength(UiUnit.Px, 12f).Pixels(300f, screen));
        Assert.Equal(150f, new UiLength(UiUnit.Percent, 50f).Pixels(300f, screen));
        Assert.Equal(40f, new UiLength(UiUnit.Vw, 10f).Pixels(300f, screen));
        Assert.Equal(20f, new UiLength(UiUnit.Vh, 10f).Pixels(300f, screen));
        Assert.Equal(20f, new UiLength(UiUnit.VMin, 10f).Pixels(300f, screen));
        Assert.Equal(40f, new UiLength(UiUnit.VMax, 10f).Pixels(300f, screen));
        Assert.Null(UiLength.Auto.Pixels(300f, screen));

        // In whole pixels, and tenths of a share; in pixels for one the layout worked out.
        Assert.Equal(new UiLength(UiUnit.Px, 12f), new UiLength(UiUnit.Px, 3f).Of(12.4f, 300f, screen));
        Assert.Equal(new UiLength(UiUnit.Percent, 33.3f), new UiLength(UiUnit.Percent, 1f).Of(99.9f, 300f, screen));
        Assert.Equal(new UiLength(UiUnit.Vh, 25f), new UiLength(UiUnit.Vh, 1f).Of(50f, 300f, screen));
        Assert.Equal(new UiLength(UiUnit.Px, 33f), UiLength.Auto.Of(33.3f, 300f, screen));
        Assert.Equal(new UiLength(UiUnit.Px, 50f), new UiLength(UiUnit.Percent, 1f).Of(50f, 0f, screen));
        Assert.Equal("{\"Px\":0}", new UiLength(UiUnit.Px, 1f).Of(-0.2f, 300f, screen).Json);
    }

    /// <summary>
    /// An element placed by its insets is moved by them, in the document's pixels: by its left and
    /// its top, from what its sheets make them, in what they are measured in; by its right where
    /// only that places it; from where it is where the layout works both out. Put back, the drag
    /// writes what each held itself.
    /// </summary>
    [Fact]
    public void AnElementPlacedByItsInsetsIsMovedByThem()
    {
        var canvas = new Canvas();
        canvas.Lay(5, new(200f, 100f), new(300f, 40f), new(1000f, 800f), scale: 2f, placed: true);
        canvas.Length(5, "left", "\"Auto\"", Px(300f));
        canvas.Length(5, "top", Px(40f));

        UiCanvasDrag drag = Assert.IsType<UiCanvasDrag>(UiCanvasDrag.Move(canvas, [5, 9], Screen));
        Assert.Equal([5UL], drag.Elements);
        Assert.Equal((CanvasEdges.None, "move"), (drag.Edges, drag.Name));

        // Twenty of the screen's pixels are ten of the document's.
        Dictionary<string, ChoiceChange> moved = Written(drag.To(new Vector2(20f, -10f)));
        Assert.Equal(["left", "top"], moved.Keys);
        Assert.Equal(("\"Auto\"", Px(310f)), (moved["left"].Before, moved["left"].After));
        Assert.Equal((Px(40f), Px(35f)), (moved["top"].Before, moved["top"].After));
        Assert.All(moved.Values, change => Assert.Equal((5UL, new ComponentId(11)), (change.Entity, change.Component)));

        Dictionary<string, ChoiceChange> back = Written(drag.Back());
        Assert.All(back.Values, change => Assert.Equal(change.Before, change.After));
        Assert.Equal(["left", "top"], back.Keys);

        // By its right and its bottom where only they place it; in a share of what it is within.
        canvas.Lay(6, new(100f, 100f), new(850f, 600f), new(1000f, 800f), scale: 1f, placed: true);
        canvas.Length(6, "right", Px(50f));
        canvas.Length(6, "bottom", new UiLength(UiUnit.Percent, 10f).Json);
        Dictionary<string, ChoiceChange> anchored = Written(UiCanvasDrag.Move(canvas, [6], Screen)!.To(new Vector2(10f, 16f)));
        Assert.Equal(["right", "bottom"], anchored.Keys);
        Assert.Equal(Px(40f), anchored["right"].After);
        Assert.Equal(new UiLength(UiUnit.Percent, 8f).Json, anchored["bottom"].After);

        // Where the layout works out both, from where it is.
        canvas.Lay(7, new(100f, 100f), new(120f, 80f), new(1000f, 800f), scale: 1f, placed: true);
        Dictionary<string, ChoiceChange> loose = Written(UiCanvasDrag.Move(canvas, [7], Screen)!.To(new Vector2(5f, 5f)));
        Assert.Equal((Px(125f), Px(85f)), (loose["left"].After, loose["top"].After));

        // One in its parent's flow is not moved by its insets, and one not drawn not at all.
        canvas.Lay(8, new(100f, 100f), default, new(1000f, 800f), scale: 1f, placed: false);
        Assert.Null(UiCanvasDrag.Move(canvas, [8, 9], Screen));
        Assert.False(UiCanvasDrag.IsPlaced(canvas, 8));
        Assert.True(UiCanvasDrag.IsPlaced(canvas, 7));
        Assert.False(UiCanvasDrag.IsPlaced(canvas, 9));
    }

    /// <summary>
    /// An element is sized by its edges, from its width and height as its sheets make them, or its
    /// size where the layout works them out, never below nothing; an absolute element's left going
    /// with its left edge where that places it, its right with its right edge where that does, so
    /// the other edge stays; one in the flow sized by its right and its bottom alone.
    /// </summary>
    [Fact]
    public void AnElementIsSizedByItsEdges()
    {
        var canvas = new Canvas();
        canvas.Lay(5, new(200f, 100f), new(300f, 40f), new(1000f, 800f), scale: 1f, placed: true);
        canvas.Length(5, "width", Px(200f));

        UiCanvasDrag corner = Assert.IsType<UiCanvasDrag>(UiCanvasDrag.Resize(canvas, 5, CanvasEdges.Right | CanvasEdges.Bottom, Screen));
        Assert.Equal("resize", corner.Name);
        Dictionary<string, ChoiceChange> grown = Written(corner.To(new Vector2(20f, 10f)));
        Assert.Equal(["width", "height"], grown.Keys);
        Assert.Equal((Px(220f), Px(110f)), (grown["width"].After, grown["height"].After));
        Assert.Equal("\"Auto\"", grown["height"].Before);

        Dictionary<string, ChoiceChange> left = Written(UiCanvasDrag.Resize(canvas, 5, CanvasEdges.Left, Screen)!.To(new Vector2(-30f, 0f)));
        Assert.Equal((Px(230f), Px(270f)), (left["width"].After, left["left"].After));
        Dictionary<string, ChoiceChange> gone = Written(UiCanvasDrag.Resize(canvas, 5, CanvasEdges.Left | CanvasEdges.Top, Screen)!.To(new Vector2(500f, 30f)));
        Assert.Equal((Px(0f), Px(500f)), (gone["width"].After, gone["left"].After));
        Assert.Equal((Px(70f), Px(70f)), (gone["height"].After, gone["top"].After));

        // Placed by its right: its right goes with its right edge, and stays with its left.
        canvas.Lay(6, new(200f, 100f), new(750f, 40f), new(1000f, 800f), scale: 1f, placed: true);
        canvas.Length(6, "right", Px(50f));
        canvas.Length(6, "width", Px(200f));
        Dictionary<string, ChoiceChange> right = Written(UiCanvasDrag.Resize(canvas, 6, CanvasEdges.Right, Screen)!.To(new Vector2(20f, 0f)));
        Assert.Equal((Px(220f), Px(30f)), (right["width"].After, right["right"].After));
        Dictionary<string, ChoiceChange> leftOfRight = Written(UiCanvasDrag.Resize(canvas, 6, CanvasEdges.Left, Screen)!.To(new Vector2(-20f, 0f)));
        Assert.Equal(["width"], leftOfRight.Keys);

        // In the flow: in a share, as it was; by its right and its bottom alone.
        canvas.Lay(7, new(200f, 50f), new(20f, 20f), new(400f, 400f), scale: 1f, placed: false);
        canvas.Length(7, "width", new UiLength(UiUnit.Percent, 50f).Json);
        UiCanvasDrag shared = UiCanvasDrag.Resize(canvas, 7, CanvasEdges.Right, Screen)!;
        Dictionary<string, ChoiceChange> share = Written(shared.To(new Vector2(40f, 0f)));
        Assert.Equal(new UiLength(UiUnit.Percent, 60f).Json, share["width"].After);
        ChoiceChange undone = Assert.IsType<ChoiceChange>(shared.Back());
        Assert.Equal(("width", undone.Before), (undone.Path, undone.After));

        // Put back, a length a sheet sets is what the element held itself, not what the sheet makes it.
        canvas.Lay(8, new(120f, 40f), default, new(400f, 400f), scale: 1f, placed: false);
        canvas.Length(8, "width", "\"Auto\"", Px(120f));
        ChoiceChange own = Assert.IsType<ChoiceChange>(UiCanvasDrag.Resize(canvas, 8, CanvasEdges.Right, Screen)!.Back());
        Assert.Equal(("\"Auto\"", "\"Auto\""), (own.Before, own.After));

        // One in the flow its right offsets is sized alone, its right left as it is.
        canvas.Length(7, "right", Px(10f));
        Assert.Equal(["width"], Written(UiCanvasDrag.Resize(canvas, 7, CanvasEdges.Right, Screen)!.To(new Vector2(40f, 0f))).Keys);
        Assert.Null(UiCanvasDrag.Resize(canvas, 7, CanvasEdges.Left, Screen));
        Assert.Null(UiCanvasDrag.Resize(canvas, 7, CanvasEdges.None, Screen));
        Assert.Null(UiCanvasDrag.Resize(canvas, 9, CanvasEdges.Right, Screen));
        Assert.Equal(CanvasEdges.Right | CanvasEdges.Bottom, UiCanvasDrag.EdgesOf(placed: false));
        Assert.Equal(CanvasEdges.Left | CanvasEdges.Top | CanvasEdges.Right | CanvasEdges.Bottom, UiCanvasDrag.EdgesOf(placed: true));
    }

    /// <summary>
    /// What is carried goes beside what it is over at either end of it, along the way its parent
    /// lays it out, and into it over its middle - outlined where it holds nothing; over the top
    /// element, beside what is nearest in it; and where it is already, nowhere.
    /// </summary>
    [Fact]
    public void WhatIsCarriedGoesBesideWhatItIsOverOrIntoIt()
    {
        // A column: A, B and an empty panel, then C.
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Screen"),
            Snapshots.Child(2, 1, "A"),
            Snapshots.Child(3, 1, "B"),
            Snapshots.Child(4, 1, "Panel"),
            Snapshots.Child(5, 1, "C"),
        ]));
        var canvas = new Canvas();
        canvas.Draw(1, new(0f, 0f), new(1f, 1f), flow: "Column");
        canvas.Draw(2, new(0.1f, 0.1f), new(0.9f, 0.2f));
        canvas.Draw(3, new(0.1f, 0.3f), new(0.9f, 0.4f));
        canvas.Draw(4, new(0.1f, 0.5f), new(0.9f, 0.8f));
        canvas.Draw(5, new(0.1f, 0.85f), new(0.9f, 0.95f));
        EntityViewModel[] a = [hierarchy.RowOf(2)!];

        // Over the panel's middle, into it, outlined.
        CanvasDrop into = Assert.IsType<CanvasDrop>(UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.65f), Screen));
        Assert.Equal(new Placement(4, 0), into.Drop.To);
        Assert.Equal(canvas.CanvasCorners(4), into.Into);

        // Over either end of it, before it or after it: a line along the edge.
        CanvasDrop before = UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.52f), Screen)!;
        Assert.Equal((new Placement(1, 4), (Vector2[]?)null), (before.Drop.To, before.Into));
        Assert.Equal((new Vector2(0.1f, 0.5f), new Vector2(0.9f, 0.5f)), (before.From, before.To));
        CanvasDrop after = UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.78f), Screen)!;
        Assert.Equal(new Placement(1, 5), after.Drop.To);
        Assert.Equal(0.8f, after.From.Y, 3);

        // After the last, last.
        Assert.Equal(new Placement(1, 0), UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.94f), Screen)!.Drop.To);
        Assert.Equal(new Placement(1, 0), UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.98f), Screen)!.Drop.To);

        // Between two, over the top element: beside the nearest, on the side the pointer is.
        CanvasDrop between = UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.42f), Screen)!;
        Assert.Equal(new Placement(1, 4), between.Drop.To);
        Assert.Equal(0.4f, between.From.Y, 3);

        // Over itself - what is under it is the top element - where it is: nothing.
        Assert.Null(UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(0.5f, 0.15f), Screen));
        Assert.Null(UiCanvasFlow.At(hierarchy, canvas, a, new Vector2(2f, 2f), Screen));

        // Into what is carried, never.
        canvas.Draw(6, new(0.2f, 0.12f), new(0.3f, 0.18f));
        hierarchy.Apply(Snapshots.Of(2,
        [
            Snapshots.Named(1, "Screen"),
            Snapshots.Child(2, 1, "A"),
            Snapshots.Child(3, 1, "B"),
            Snapshots.Child(4, 1, "Panel"),
            Snapshots.Child(5, 1, "C"),
            Snapshots.Child(6, 2, "In A"),
        ]));
        Assert.Null(UiCanvasFlow.At(hierarchy, canvas, [hierarchy.RowOf(2)!], new Vector2(0.25f, 0.15f), Screen));
    }

    /// <summary>A row laid out from its end puts what goes first at its right, and what goes after the nearest to its left.</summary>
    [Fact]
    public void AReversedRowIsReadFromItsEnd()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Screen"),
            Snapshots.Child(2, 1, "Row"),
            Snapshots.Child(3, 2, "First"),
            Snapshots.Child(4, 2, "Second"),
            Snapshots.Named(5, "Carried"),
        ]));
        var canvas = new Canvas();
        canvas.Draw(1, new(0f, 0f), new(1f, 1f), flow: "Column");
        canvas.Draw(2, new(0f, 0.4f), new(1f, 0.6f), flow: "RowReverse");
        canvas.Draw(3, new(0.6f, 0.45f), new(0.9f, 0.55f));
        canvas.Draw(4, new(0.2f, 0.45f), new(0.5f, 0.55f));
        canvas.Draw(5, new(0f, 0.9f), new(0.1f, 1f));
        EntityViewModel[] carried = [hierarchy.RowOf(5)!];

        // Over the right of the first, before it, its right edge marked.
        CanvasDrop first = UiCanvasFlow.At(hierarchy, canvas, carried, new Vector2(0.88f, 0.5f), Screen)!;
        Assert.Equal(new Placement(2, 3), first.Drop.To);
        Assert.Equal((new Vector2(0.9f, 0.45f), new Vector2(0.9f, 0.55f)), (first.From, first.To));

        // Over the left of the second, after it, last.
        CanvasDrop last = UiCanvasFlow.At(hierarchy, canvas, carried, new Vector2(0.22f, 0.5f), Screen)!;
        Assert.Equal(new Placement(2, 0), last.Drop.To);
        Assert.Equal(0.2f, last.From.X, 3);

        Assert.Equal(UiFlow.RowReverse, UiCanvasDrag.FlowOf(canvas, 2));
        Assert.Equal(UiFlow.Column, UiCanvasDrag.FlowOf(canvas, 1));
        Assert.Equal(UiFlow.Row, UiCanvasDrag.FlowOf(canvas, 3));
        Assert.Equal(UiFlow.Row, UiCanvasDrag.FlowOf(canvas, 99));
    }

    /// <summary>A block lays out what it holds downwards, and a grid across, whatever their direction says.</summary>
    [Fact]
    public void ABlockFlowsDownAndAGridAcross()
    {
        var canvas = new Canvas();
        canvas.Draw(1, new(0f, 0f), new(1f, 1f), flow: "RowReverse");
        canvas.Draw(2, new(0f, 0f), new(1f, 1f), flow: "ColumnReverse");
        canvas.Draw(3, new(0f, 0f), new(1f, 1f), flow: "Row");
        canvas.Draw(4, new(0f, 0f), new(1f, 1f), flow: "ColumnReverse");
        canvas.Display(1, "Block");
        canvas.Display(2, "Grid");

        Assert.Equal(UiFlow.Column, UiCanvasDrag.FlowOf(canvas, 1));
        Assert.Equal(UiFlow.Row, UiCanvasDrag.FlowOf(canvas, 2));
        Assert.Equal(UiFlow.Row, UiCanvasDrag.FlowOf(canvas, 3));
        Assert.Equal(UiFlow.ColumnReverse, UiCanvasDrag.FlowOf(canvas, 4));
    }

    /// <summary>Text typed on the canvas is one change of the element's text, named as the inspector names it; the text as it was, none.</summary>
    [Fact]
    public void TextTypedOnTheCanvasIsOneChange()
    {
        var canvas = new Canvas();
        canvas.Hold(5, "Text", "0", "\"Settings\"");

        UiCanvasText typing = Assert.IsType<UiCanvasText>(UiCanvasText.Of(canvas, 5));
        Assert.Equal((5UL, "Settings"), (typing.Element, typing.Typed));
        Assert.Null(typing.Done());

        typing.Typed = "Réglages \"vite\"";
        ChoiceChange done = Assert.IsType<ChoiceChange>(typing.Done());
        Assert.Equal((5UL, new ComponentId(12), "0", "\"Settings\""), (done.Entity, done.Component, done.Path, done.Before));
        Assert.Equal("\"Réglages \\\"vite\\\"\"", done.After);
        Assert.Equal("Text.0 to \"Réglages \"vite\"\"", done.Name);

        canvas.Hold(6, "Text", "0", "{\"Px\":1.0}");
        Assert.Null(UiCanvasText.Of(canvas, 6));
        Assert.Null(UiCanvasText.Of(canvas, 7));
    }

    /// <summary>Each length a change writes, by its path; one change or several.</summary>
    private static Dictionary<string, ChoiceChange> Written(Change? change) =>
        (change switch
        {
            ChoiceChange one => [one],
            ManyChange many => many.Changes.Cast<ChoiceChange>(),
            _ => throw new Xunit.Sdk.XunitException("nothing written"),
        }).ToDictionary(each => each.Path, StringComparer.Ordinal);

    /// <summary>A canvas a test lays out: where each element is drawn, how it is laid out, and what it and its copy hold.</summary>
    private sealed class Canvas : ISceneOverlay
    {
        /// <summary>The copy drawn for an element is it plus this.</summary>
        private const ulong Copied = 1000;

        private readonly List<(ulong Id, Vector2 Min, Vector2 Max)> _drawn = [];
        private readonly Dictionary<ulong, UiCanvasLaid> _laid = [];
        private readonly Dictionary<(ulong, string, string), string> _held = [];

        /// <summary>Lays an element out, every length of its own and its copy's worked out by the layout.</summary>
        public void Lay(ulong id, Vector2 size, Vector2 offset, Vector2 within, float scale, bool placed)
        {
            _laid[id] = new UiCanvasLaid(id + Copied, size, offset, within, scale);
            foreach (string path in (string[])["left", "right", "top", "bottom", "width", "height"])
            {
                Length(id, path, "\"Auto\"");
            }

            Hold(id + Copied, "Node", "position_type", placed ? "\"Absolute\"" : "\"Relative\"");
        }

        /// <summary>Draws an element over a box of the canvas, on top of what is drawn already, laying out what it holds as <paramref name="flow"/> says.</summary>
        public void Draw(ulong id, Vector2 min, Vector2 max, string flow = "Row")
        {
            _drawn.Add((id, min, max));
            _laid[id] = new UiCanvasLaid(id + Copied, (max - min) * Screen, default, Screen, 1f);
            Hold(id + Copied, "Node", "flex_direction", $"\"{flow}\"");
            Hold(id + Copied, "Node", "display", "\"Flex\"");
        }

        /// <summary>Has an element laid out as a block or a grid.</summary>
        public void Display(ulong id, string display) => Hold(id + Copied, "Node", "display", $"\"{display}\"");

        /// <summary>Gives an element a length of its own, and its copy one its sheets make it, the same unless said.</summary>
        public void Length(ulong id, string path, string own, string? styled = null)
        {
            Hold(id, "Node", path, own);
            Hold(id + Copied, "Node", path, styled ?? own);
        }

        public void Hold(ulong entity, string component, string path, string value) => _held[(entity, component, path)] = value;

        public IReadOnlyList<ulong> CanvasPick(Vector2 at) =>
            [.. Enumerable.Reverse(_drawn).Where(each => at.X >= each.Min.X && at.X <= each.Max.X && at.Y >= each.Min.Y && at.Y <= each.Max.Y).Select(each => each.Id)];

        public Vector2[]? CanvasCorners(ulong element) =>
            _drawn.FindIndex(each => each.Id == element) is int at and >= 0
                ? [_drawn[at].Min, new(_drawn[at].Max.X, _drawn[at].Min.Y), _drawn[at].Max, new(_drawn[at].Min.X, _drawn[at].Max.Y)]
                : null;

        public UiCanvasLaid? CanvasLaid(ulong element) => _laid.TryGetValue(element, out UiCanvasLaid laid) ? laid : null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component, string path) =>
            _held.TryGetValue((entity, component, path), out string? value) ? (new ComponentId(component == "Node" ? 11u : 12u), value) : null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) => null;

        public IReadOnlyList<SceneMarker> Markers() => [];

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => [];

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => [];

        public void Place(IReadOnlyList<Placed> moves)
        {
        }

        public FieldEdit? Field(ulong entity, string component, string field) => null;

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked) => [];

        public SceneDraw Draw(SceneDraw wanted) => wanted;
    }
}
