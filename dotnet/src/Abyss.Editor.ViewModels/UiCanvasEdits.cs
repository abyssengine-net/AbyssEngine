using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a length of a UI element's layout is measured in: bevy_ui's <c>Val</c>, by its variants' names.</summary>
public enum UiUnit
{
    /// <summary>Worked out by the layout.</summary>
    Auto,

    /// <summary>The document's pixels.</summary>
    Px,

    /// <summary>Hundredths of what it is a share of, its parent's mostly.</summary>
    Percent,

    /// <summary>Hundredths of the screen's width.</summary>
    Vw,

    /// <summary>Hundredths of the screen's height.</summary>
    Vh,

    /// <summary>Hundredths of the screen's shorter side.</summary>
    VMin,

    /// <summary>Hundredths of the screen's longer side.</summary>
    VMax,
}

/// <summary>A length of a UI element's layout, as bevy_ui's <c>Val</c> holds one: how many, of what.</summary>
/// <param name="Unit">What it is measured in.</param>
/// <param name="Value">How many; nothing for <see cref="UiUnit.Auto"/>.</param>
public readonly record struct UiLength(UiUnit Unit, float Value)
{
    /// <summary>One the layout works out.</summary>
    public static UiLength Auto { get; } = new(UiUnit.Auto, 0f);

    /// <summary>The length as the engine writes one: <c>"Auto"</c>, or <c>{"Px":12}</c>.</summary>
    public string Json => Unit == UiUnit.Auto
        ? "\"Auto\""
        : $"{{\"{Unit}\":{Value.ToString("R", CultureInfo.InvariantCulture)}}}";

    /// <summary>Reads a length as the engine writes one, or null for anything else.</summary>
    public static UiLength? Read(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString() == nameof(UiUnit.Auto) ? Auto : null;
            }

            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().ToList() is not [JsonProperty only]
                || only.Value.ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            UiUnit? unit = only.Name switch
            {
                nameof(UiUnit.Px) => UiUnit.Px,
                nameof(UiUnit.Percent) => UiUnit.Percent,
                nameof(UiUnit.Vw) => UiUnit.Vw,
                nameof(UiUnit.Vh) => UiUnit.Vh,
                nameof(UiUnit.VMin) => UiUnit.VMin,
                nameof(UiUnit.VMax) => UiUnit.VMax,
                _ => null,
            };
            return unit is { } known ? new UiLength(known, only.Value.GetSingle()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// How many of the document's pixels long it is, where a share of it is of
    /// <paramref name="within"/> of them and the screen is <paramref name="screen"/>; null for one
    /// the layout works out.
    /// </summary>
    public float? Pixels(float within, Vector2 screen) => Unit switch
    {
        UiUnit.Px => Value,
        UiUnit.Percent => Value * within / 100f,
        UiUnit.Vw => Value * screen.X / 100f,
        UiUnit.Vh => Value * screen.Y / 100f,
        UiUnit.VMin => Value * MathF.Min(screen.X, screen.Y) / 100f,
        UiUnit.VMax => Value * MathF.Max(screen.X, screen.Y) / 100f,
        _ => null,
    };

    /// <summary>
    /// A length measured as this one is and <paramref name="pixels"/> of the document's pixels long:
    /// in whole pixels, as one the layout worked out is given; in tenths of a share.
    /// </summary>
    public UiLength Of(float pixels, float within, Vector2 screen)
    {
        float each = new UiLength(Unit, 1f).Pixels(within, screen) ?? 0f;

        // Plus zero, so a length rounded up from below it is written 0 and not -0.
        return Unit is UiUnit.Auto or UiUnit.Px || !float.IsFinite(each) || each <= 0f
            ? new UiLength(UiUnit.Px, MathF.Round(pixels) + 0f)
            : new UiLength(Unit, MathF.Round(pixels / each, 1) + 0f);
    }
}

/// <summary>Which edges of an element a handle on the canvas moves; none for the whole element.</summary>
[Flags]
public enum CanvasEdges
{
    /// <summary>None: the whole element.</summary>
    None = 0,

    /// <summary>Its left edge.</summary>
    Left = 1,

    /// <summary>Its top edge.</summary>
    Top = 2,

    /// <summary>Its right edge.</summary>
    Right = 4,

    /// <summary>Its bottom edge.</summary>
    Bottom = 8,
}

/// <summary>Which way a parent lays out what is in it: bevy_ui's <c>FlexDirection</c>, block and grid read as the nearest.</summary>
public enum UiFlow
{
    /// <summary>Left to right.</summary>
    Row,

    /// <summary>Top to bottom.</summary>
    Column,

    /// <summary>Right to left.</summary>
    RowReverse,

    /// <summary>Bottom to top.</summary>
    ColumnReverse,
}

/// <summary>
/// A drag on the canvas of a UI document open on its own that moves elements placed by their insets,
/// or sizes one: begun from what the element's sheets make of it, its own <c>Node</c> written as the
/// pointer goes on, one change each frame for everything it holds, which the history folds into one
/// while the canvas is held. Engine thread, where the overlay is asked.
/// </summary>
/// <remarks>
/// <para>
/// <b>Moved by the inset that places it.</b> An absolute element is moved by its left — or by its
/// right, where its left is worked out by the layout and its right is not — and by its top or its
/// bottom alike: each in what it was measured in, and in pixels where the layout worked it out.
/// </para>
/// <para>
/// <b>Sized by its width and its height</b>, from what they were, or from its size where the layout
/// worked them out; an absolute element's left or top going with the edge on that side, where that
/// is what places it, so the other edge stays where it was. One in its parent's flow is sized by its
/// right and its bottom edges alone, as the layout places its left and its top.
/// </para>
/// </remarks>
public sealed class UiCanvasDrag
{
    /// <summary>The lengths of an element's <c>Node</c> a drag may write.</summary>
    private static readonly string[] Lengths = ["left", "right", "top", "bottom", "width", "height"];

    private readonly List<Held> _held;

    private UiCanvasDrag(List<Held> held, CanvasEdges edges)
    {
        _held = held;
        Edges = edges;
    }

    /// <summary>The edges of the one element it sizes, or none for a drag moving what it holds.</summary>
    public CanvasEdges Edges { get; }

    /// <summary>What it moves or sizes.</summary>
    public IReadOnlyList<ulong> Elements => [.. _held.Select(held => held.Element)];

    /// <summary>What it does, as a menu reads it.</summary>
    public string Name => Edges == CanvasEdges.None ? "move" : "resize";

    /// <summary>
    /// A drag moving each of <paramref name="elements"/> its sheets place by its insets, on a screen
    /// <paramref name="screen"/> of the screen's pixels; null where none is.
    /// </summary>
    public static UiCanvasDrag? Move(ISceneOverlay overlay, IEnumerable<ulong> elements, Vector2 screen)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(elements);

        List<Held> held = [.. elements.Select(element => Hold(overlay, element, screen)).OfType<Held>().Where(each => each.Placed)];
        return held.Count == 0 ? null : new UiCanvasDrag(held, CanvasEdges.None);
    }

    /// <summary>
    /// A drag sizing <paramref name="element"/> by its <paramref name="edges"/>; null where it is
    /// not drawn, or it is in its parent's flow and a left or a top edge is asked for.
    /// </summary>
    public static UiCanvasDrag? Resize(ISceneOverlay overlay, ulong element, CanvasEdges edges, Vector2 screen)
    {
        ArgumentNullException.ThrowIfNull(overlay);

        if (edges == CanvasEdges.None || Hold(overlay, element, screen) is not { } held || (edges & ~EdgesOf(held.Placed)) != 0)
        {
            return null;
        }

        return new UiCanvasDrag([held], edges);
    }

    /// <summary>The edges an element is sized by: all four for one placed by its insets, its right and its bottom for one in the flow.</summary>
    public static CanvasEdges EdgesOf(bool placed) =>
        placed ? CanvasEdges.Left | CanvasEdges.Top | CanvasEdges.Right | CanvasEdges.Bottom : CanvasEdges.Right | CanvasEdges.Bottom;

    /// <summary>Whether <paramref name="element"/>'s sheets place it by its insets, as an absolute element, and not in its parent's flow.</summary>
    public static bool IsPlaced(ISceneOverlay overlay, ulong element)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        return overlay.CanvasLaid(element) is { } laid && Named(overlay.Choice(laid.Drawn, "Node", "position_type")?.Value) == "Absolute";
    }

    /// <summary>
    /// The way <paramref name="element"/> lays out what is in it, as its sheets have it: its flex
    /// direction, a block's top to bottom and a grid's left to right.
    /// </summary>
    public static UiFlow FlowOf(ISceneOverlay overlay, ulong element)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (overlay.CanvasLaid(element) is not { } laid)
        {
            return UiFlow.Row;
        }

        return Named(overlay.Choice(laid.Drawn, "Node", "display")?.Value) switch
        {
            "Block" => UiFlow.Column,
            "Grid" => UiFlow.Row,
            _ => Named(overlay.Choice(laid.Drawn, "Node", "flex_direction")?.Value) switch
            {
                "Column" => UiFlow.Column,
                "RowReverse" => UiFlow.RowReverse,
                "ColumnReverse" => UiFlow.ColumnReverse,
                _ => UiFlow.Row,
            },
        };
    }

    /// <summary>
    /// The change it makes with the pointer gone <paramref name="by"/> of the screen's pixels from
    /// where it was pressed: every length it writes, each from what it was as the drag began.
    /// </summary>
    public Change? To(Vector2 by)
    {
        var changes = new List<Change>();
        foreach (Held held in _held)
        {
            Vector2 pixels = by / held.Laid.Scale;
            foreach ((string path, UiLength value) in Edges == CanvasEdges.None ? Moved(held, pixels) : Sized(held, Edges, pixels))
            {
                changes.Add(new ChoiceChange(held.Element, held.Node, path, held.Own[path], value.Json, Name));
            }
        }

        return changes.Count switch
        {
            0 => null,
            1 => changes[0],
            _ => new ManyChange(changes, Name),
        };
    }

    /// <summary>The change putting back everything it wrote as it was, which folds the drag away.</summary>
    public Change? Back() => To(Vector2.Zero) switch
    {
        ChoiceChange one => one with { After = one.Before },
        ManyChange many => many with { Changes = [.. many.Changes.OfType<ChoiceChange>().Select(each => each with { After = each.Before })] },
        _ => null,
    };

    /// <summary>
    /// What a drag holds of an element: how it is laid out, its lengths as its sheets have them and
    /// as it holds them itself, and whether its sheets place it by its insets; null where it is not
    /// drawn or holds no <c>Node</c>.
    /// </summary>
    private static Held? Hold(ISceneOverlay overlay, ulong element, Vector2 screen)
    {
        if (overlay.CanvasLaid(element) is not { } laid || !(laid.Scale > 0f))
        {
            return null;
        }

        var styled = new Dictionary<string, UiLength>(StringComparer.Ordinal);
        var own = new Dictionary<string, string>(StringComparer.Ordinal);
        ComponentId node = default;
        foreach (string path in Lengths)
        {
            if (overlay.Choice(element, "Node", path) is not { } mine)
            {
                return null;
            }

            node = mine.Component;
            own[path] = mine.Value;
            styled[path] = UiLength.Read(overlay.Choice(laid.Drawn, "Node", path)?.Value) ?? UiLength.Read(mine.Value) ?? UiLength.Auto;
        }

        bool placed = Named(overlay.Choice(laid.Drawn, "Node", "position_type")?.Value) == "Absolute";
        return new Held(element, node, laid, screen / laid.Scale, placed, styled, own);
    }

    /// <summary>Where an element placed by its insets goes, moved <paramref name="by"/> of the document's pixels.</summary>
    private static IEnumerable<(string Path, UiLength Value)> Moved(Held held, Vector2 by)
    {
        yield return Inset(held, Axis.Across, by.X);
        yield return Inset(held, Axis.Down, by.Y);
    }

    /// <summary>
    /// The inset an element placed by its insets is placed by along <paramref name="axis"/> — its
    /// start's, unless the layout works that out and not its end's — moved <paramref name="by"/> of
    /// the document's pixels.
    /// </summary>
    private static (string Path, UiLength Value) Inset(Held held, Axis axis, float by)
    {
        UiLength start = held.Styled[axis.Start];
        UiLength end = held.Styled[axis.End];
        float within = axis.Of(held.Laid.Within);
        if (start.Unit != UiUnit.Auto || end.Unit == UiUnit.Auto)
        {
            float from = start.Pixels(within, held.Screen) ?? axis.Of(held.Laid.Offset);
            return (axis.Start, start.Of(from + by, within, held.Screen));
        }

        return (axis.End, end.Of(end.Pixels(within, held.Screen)!.Value - by, within, held.Screen));
    }

    /// <summary>What an element's <paramref name="edges"/> moved <paramref name="by"/> of the document's pixels size it to, and place it at.</summary>
    private static IEnumerable<(string Path, UiLength Value)> Sized(Held held, CanvasEdges edges, Vector2 by)
    {
        foreach ((Axis axis, CanvasEdges low, CanvasEdges high, float moved) in (IEnumerable<(Axis, CanvasEdges, CanvasEdges, float)>)
            [(Axis.Across, CanvasEdges.Left, CanvasEdges.Right, by.X), (Axis.Down, CanvasEdges.Top, CanvasEdges.Bottom, by.Y)])
        {
            if ((edges & (low | high)) == 0)
            {
                continue;
            }

            float within = axis.Of(held.Laid.Within);
            UiLength length = held.Styled[axis.Size];
            float was = length.Pixels(within, held.Screen) ?? axis.Of(held.Laid.Size);
            UiLength sized = length.Of(MathF.Max(0f, (edges & high) != 0 ? was + moved : was - moved), within, held.Screen);
            yield return (axis.Size, sized);

            if (!held.Placed)
            {
                continue;
            }

            // The edge on the side that places it goes with the drag, as far as the size grew; the
            // other side's stays where it is by itself.
            float grown = (sized.Pixels(within, held.Screen) ?? was) - was;
            bool byStart = held.Styled[axis.Start].Unit != UiUnit.Auto || held.Styled[axis.End].Unit == UiUnit.Auto;
            if ((edges & low) != 0 && byStart)
            {
                yield return Inset(held, axis, -grown);
            }
            else if ((edges & high) != 0 && !byStart)
            {
                yield return Inset(held, axis, grown);
            }
        }
    }

    /// <summary>The name a JSON string holds — an enum without anything in it, as the engine writes one — or null.</summary>
    private static string? Named(string? json) => json is not null ? UiCanvasText.TextOf(json) : null;

    /// <summary>One way across the screen: the lengths that lay an element out along it.</summary>
    /// <param name="Start">The inset at its start.</param>
    /// <param name="End">The inset at its end.</param>
    /// <param name="Size">The element's size along it.</param>
    /// <param name="Vertical">Whether it goes down the screen, not across it.</param>
    private sealed record Axis(string Start, string End, string Size, bool Vertical)
    {
        public static Axis Across { get; } = new("left", "right", "width", false);

        public static Axis Down { get; } = new("top", "bottom", "height", true);

        /// <summary>The part of <paramref name="both"/> along it.</summary>
        public float Of(Vector2 both) => Vertical ? both.Y : both.X;
    }

    /// <summary>What a drag holds of one element.</summary>
    /// <param name="Element">The element of the draft.</param>
    /// <param name="Node">Its <c>Node</c>, as the world numbers it.</param>
    /// <param name="Laid">How it is laid out, as the drag began.</param>
    /// <param name="Screen">The screen, in the document's pixels.</param>
    /// <param name="Placed">Whether its sheets place it by its insets.</param>
    /// <param name="Styled">Its lengths as its sheets have them.</param>
    /// <param name="Own">Its lengths as it holds them itself, which a change takes back to.</param>
    private sealed record Held(ulong Element, ComponentId Node, UiCanvasLaid Laid, Vector2 Screen, bool Placed, Dictionary<string, UiLength> Styled, Dictionary<string, string> Own);
}

/// <summary>
/// Where letting go of elements dragged on the canvas puts them in the flow of the element they are
/// over, as the hierarchy would drop them; and the mark that says so.
/// </summary>
/// <param name="Drop">What letting go does.</param>
/// <param name="From">One end of the line marking where it goes beside another, as a share of the canvas.</param>
/// <param name="To">Its other end.</param>
/// <param name="Into">The corners of an element it goes into with nothing else in it, as shares of the canvas, outlined in place of a line; null for a line.</param>
public sealed record CanvasDrop(HierarchyDrop Drop, Vector2 From, Vector2 To, Vector2[]? Into);

/// <summary>
/// Where what is dragged on the canvas of a UI document open on its own goes in the flow of what it
/// is over. Engine thread, where the overlay is asked.
/// </summary>
/// <remarks>
/// <para>
/// <b>Into what it is over, or beside it.</b> Over the middle half of an element that can hold
/// others, along the way its parent lays it out, it goes into it; over either end, or over text,
/// beside it — before it or after it, as the half it is over says. Over the document's top element
/// it goes into that.
/// </para>
/// <para>
/// <b>Among what is in it by where the pointer is</b>: beside the one nearest the pointer, on the side
/// it is over, along the way the element lays out what it holds; last where it holds nothing.
/// </para>
/// </remarks>
public static class UiCanvasFlow
{
    /// <summary>How much of an element's length at each end along its parent's flow puts what is dropped beside it rather than in it.</summary>
    public const float Beside = 0.25f;

    /// <summary>
    /// Where letting go of <paramref name="dragged"/> at <paramref name="at"/>, a share of the canvas
    /// of a screen <paramref name="screen"/> of its pixels, puts them; null over nothing, or where it
    /// changes nothing.
    /// </summary>
    public static CanvasDrop? At(HierarchyViewModel tree, ISceneOverlay overlay, IReadOnlyList<EntityViewModel> dragged, Vector2 at, Vector2 screen)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(dragged);

        // In the screen's pixels, so nearness is the same each way.
        Vector2 point = at * screen;
        (Vector2 Min, Vector2 Max)? Bounds(ulong element) =>
            overlay.CanvasCorners(element) is { Length: > 0 } corners
                ? (corners.Aggregate(Vector2.Min) * screen, corners.Aggregate(Vector2.Max) * screen)
                : null;
        Vector2 Share(Vector2 pixel) => pixel / screen;

        var carried = new HashSet<ulong>(dragged.Select(row => row.Id));
        bool Carried(EntityViewModel row)
        {
            for (EntityViewModel? up = row; up is not null; up = up.Parent == 0 ? null : tree.RowOf(up.Parent))
            {
                if (carried.Contains(up.Id))
                {
                    return true;
                }
            }

            return false;
        }

        if (overlay.CanvasPick(at).Select(tree.RowOf).FirstOrDefault(row => row is not null && !Carried(row)) is not { } over
            || Bounds(over.Id) is not { } box)
        {
            return null;
        }

        // Over either end of what it is over, or over text, beside it in its parent; else into it.
        EntityViewModel into = over;
        EntityViewModel? beside = null;
        if (over.Parent != 0 && tree.RowOf(over.Parent) is { } parent)
        {
            float along = Along(UiCanvasDrag.FlowOf(overlay, parent.Id), box, point);
            if (tree.WhyNotMadeUnder(over) is not null || along < Beside || along > 1f - Beside)
            {
                (into, beside) = (parent, over);
            }
        }

        UiFlow flow = UiCanvasDrag.FlowOf(overlay, into.Id);
        List<(EntityViewModel Row, (Vector2 Min, Vector2 Max) Box)> held = [];
        foreach (EntityViewModel child in tree.ChildrenOf(into.Id))
        {
            if (!carried.Contains(child.Id) && Bounds(child.Id) is { } bounds)
            {
                held.Add((child, bounds));
            }
        }

        int next = beside is null ? -1 : held.FindIndex(each => each.Row.Id == beside.Id);
        if (next < 0)
        {
            if (held.Count == 0)
            {
                return tree.DropAt(dragged, into, DropSide.Onto) is { } empty && overlay.CanvasCorners(into.Id) is { } corners
                    ? new CanvasDrop(empty, default, default, corners)
                    : null;
            }

            next = held.Select((each, i) => (Distance: Vector2.Distance(point, Vector2.Clamp(point, each.Box.Min, each.Box.Max)), i)).MinBy(each => each.Distance).i;
        }

        (EntityViewModel nearest, (Vector2 Min, Vector2 Max) near) = held[next];
        bool after = Along(flow, near, point) >= 0.5f;
        HierarchyDrop? drop = !after ? tree.DropAt(dragged, nearest, DropSide.Above)
            : next + 1 < held.Count ? tree.DropAt(dragged, held[next + 1].Row, DropSide.Above)
            : tree.DropAt(dragged, into, DropSide.Onto);
        if (drop is null)
        {
            return null;
        }

        (Vector2 from, Vector2 to) = Edge(flow, near, after);
        return new CanvasDrop(drop, Share(from), Share(to), null);
    }

    /// <summary>
    /// How far along <paramref name="box"/> <paramref name="point"/> is in the way <paramref name="flow"/>
    /// goes: zero at the end what is laid out first is at, one at the other.
    /// </summary>
    private static float Along(UiFlow flow, (Vector2 Min, Vector2 Max) box, Vector2 point)
    {
        Vector2 size = Vector2.Max(box.Max - box.Min, new Vector2(1e-3f));
        return flow switch
        {
            UiFlow.Row => (point.X - box.Min.X) / size.X,
            UiFlow.RowReverse => (box.Max.X - point.X) / size.X,
            UiFlow.Column => (point.Y - box.Min.Y) / size.Y,
            _ => (box.Max.Y - point.Y) / size.Y,
        };
    }

    /// <summary>The edge of <paramref name="box"/> what goes before it — or after it — is at, in the way <paramref name="flow"/> goes.</summary>
    private static (Vector2 From, Vector2 To) Edge(UiFlow flow, (Vector2 Min, Vector2 Max) box, bool after)
    {
        bool atMin = flow is UiFlow.Row or UiFlow.Column ? !after : after;
        if (flow is UiFlow.Row or UiFlow.RowReverse)
        {
            float x = atMin ? box.Min.X : box.Max.X;
            return (new Vector2(x, box.Min.Y), new Vector2(x, box.Max.Y));
        }

        float y = atMin ? box.Min.Y : box.Max.Y;
        return (new Vector2(box.Min.X, y), new Vector2(box.Max.X, y));
    }
}

/// <summary>
/// An element's text typed on the canvas, where it is drawn: given as one change as the box is let
/// go of, as the inspector gives it. Engine thread, where the overlay is asked.
/// </summary>
public sealed class UiCanvasText
{
    private readonly ComponentId _component;
    private readonly string _before;
    private readonly string _was;

    private UiCanvasText(ulong element, ComponentId component, string before, string was)
    {
        Element = element;
        _component = component;
        _before = before;
        _was = was;
        Typed = was;
    }

    /// <summary>The element whose text it is.</summary>
    public ulong Element { get; }

    /// <summary>What is typed so far.</summary>
    public string Typed { get; set; }

    /// <summary>The text <paramref name="element"/> holds, to type over; null for one that holds none.</summary>
    public static UiCanvasText? Of(ISceneOverlay overlay, ulong element)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        return overlay.Choice(element, "Text", "0") is { } held && TextOf(held.Value) is { } text
            ? new UiCanvasText(element, held.Component, held.Value, text)
            : null;
    }

    /// <summary>The change giving it what is typed, named as the inspector names it; null where nothing changed.</summary>
    public Change? Done() =>
        Typed == _was
            ? null
            : new ChoiceChange(Element, _component, "0", _before, $"\"{JsonEncodedText.Encode(Typed, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"", $"Text.0 to \"{Typed}\"");

    /// <summary>The text a value written as JSON is, or null for a value that is not a string.</summary>
    internal static string? TextOf(string value)
    {
        if (value.Length < 2 || value[0] != '"')
        {
            return null;
        }

        try
        {
            using var parsed = JsonDocument.Parse(value);
            return parsed.RootElement.ValueKind == JsonValueKind.String ? parsed.RootElement.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
