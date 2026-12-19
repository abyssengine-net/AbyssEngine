using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>A tool of the Scene panel's that paints a Tilemap, offered while one is picked.</summary>
public enum TileTool
{
    /// <summary>None: the Move, Rotate, Scale and Rect tools are the Scene panel's.</summary>
    None,

    /// <summary>Paint (B): a click lays the brush where the pointer is, and a drag lays it all the way.</summary>
    Paint,

    /// <summary>Rectangle (U): a drag fills a rectangle of cells with the brush, repeated from its corner.</summary>
    Rectangle,

    /// <summary>Fill (G): a click fills the cells joined to the one clicked, holding what it holds, with the brush's tile.</summary>
    Fill,

    /// <summary>Erase (D): a click takes the tile under the pointer away, and a drag every one it passes.</summary>
    Erase,

    /// <summary>Pick (I): a click takes the tile under the pointer up as the brush, a drag every one in a rectangle, and Paint is chosen.</summary>
    Pick,

    /// <summary>
    /// Select (S): a drag picks a rectangle of cells, with Shift adding it to those picked and with
    /// Ctrl taking it from them; a drag from a picked cell moves their tiles.
    /// </summary>
    Select,
}

/// <summary>What a rectangle dragged with the Select tool does to the cells picked.</summary>
public enum TileSelectMode
{
    /// <summary>They are its cells.</summary>
    Replace,

    /// <summary>Its cells are added to them: Shift.</summary>
    Add,

    /// <summary>Its cells are taken from them: Ctrl.</summary>
    Remove,
}

/// <summary>A tile of a brush, and where it goes from the brush's bottom left, in cells.</summary>
/// <param name="X">How many cells along X.</param>
/// <param name="Y">How many cells up Y.</param>
/// <param name="Tile">The tile.</param>
public readonly record struct BrushTile(int X, int Y, Tile Tile);

/// <summary>
/// What the Paint, Rectangle and Fill tools lay: a block of tiles, picked in the Tile Palette or
/// from a Tilemap, laid with its bottom left on the cell under the pointer.
/// </summary>
/// <param name="Width">How many cells across.</param>
/// <param name="Height">How many cells up.</param>
/// <param name="Tiles">Its tiles; a cell of the block with none is left as it is.</param>
public sealed record TileBrush(int Width, int Height, IReadOnlyList<BrushTile> Tiles)
{
    /// <summary>No tiles: the Paint, Rectangle and Fill tools lay nothing.</summary>
    public static TileBrush Empty { get; } = new(0, 0, []);

    /// <summary>Whether it holds no tile.</summary>
    public bool IsEmpty => Tiles.Count == 0;

    /// <summary>One tile.</summary>
    public static TileBrush Of(Tile tile) => tile.IsNone ? Empty : new(1, 1, [new BrushTile(0, 0, tile)]);

    /// <summary>The tile at its bottom left, or the first it has: what Fill lays.</summary>
    public Tile First => Tiles.Count == 0 ? Tile.None : Tiles.FirstOrDefault(tile => tile is { X: 0, Y: 0 }, Tiles[0]).Tile;

    /// <summary>The block mirrored across, its left on its right, each tile flipped across too.</summary>
    public TileBrush FlippedX() => this with
    {
        Tiles = [.. Tiles.Select(each => new BrushTile(Width - 1 - each.X, each.Y, each.Tile with { FlipX = !each.Tile.FlipX }))],
    };

    /// <summary>The block mirrored up, its top at its bottom, each tile flipped up too.</summary>
    public TileBrush FlippedY() => this with
    {
        Tiles = [.. Tiles.Select(each => new BrushTile(each.X, Height - 1 - each.Y, each.Tile with { FlipY = !each.Tile.FlipY }))],
    };

    /// <summary>Its tiles laid with its bottom left on the cell at <paramref name="x"/>, <paramref name="y"/>.</summary>
    public IEnumerable<PlacedTile> At(int x, int y) => Tiles.Select(each => new PlacedTile(x + each.X, y + each.Y, each.Tile));

    /// <summary>
    /// Its tiles repeated over <paramref name="area"/> from its bottom left corner, a cell of the
    /// block with no tile leaving that cell of the area as it is.
    /// </summary>
    public IEnumerable<PlacedTile> Over(TileArea area)
    {
        if (IsEmpty)
        {
            yield break;
        }

        var held = Tiles.ToDictionary(each => (each.X, each.Y), each => each.Tile);
        for (int y = area.Bottom; y <= area.Top; y++)
        {
            for (int x = area.Left; x <= area.Right; x++)
            {
                if (held.TryGetValue((Modulo(x - area.Left, Width), Modulo(y - area.Bottom, Height)), out Tile tile))
                {
                    yield return new PlacedTile(x, y, tile);
                }
            }
        }
    }

    private static int Modulo(int value, int by) => ((value % by) + by) % by;
}

/// <summary>A rectangle of a Tilemap's cells, its corners both in it.</summary>
/// <param name="Left">Its leftmost cells' X.</param>
/// <param name="Bottom">Its lowest cells' Y.</param>
/// <param name="Right">Its rightmost cells' X.</param>
/// <param name="Top">Its highest cells' Y.</param>
public readonly record struct TileArea(int Left, int Bottom, int Right, int Top)
{
    /// <summary>The rectangle with <paramref name="a"/> and <paramref name="b"/> at two of its corners.</summary>
    public static TileArea Between((int X, int Y) a, (int X, int Y) b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    /// <summary>How many cells across.</summary>
    public int Width => Right - Left + 1;

    /// <summary>How many cells up.</summary>
    public int Height => Top - Bottom + 1;
}

/// <summary>
/// The Tilemap the tools paint: its entity and the component, how big a tile is in its own units,
/// where it is in the world, and the image its tiles are slices of, empty for none.
/// </summary>
public sealed record TileTarget(ulong Entity, ComponentId Component, Vector2 TileSize, Affine World, string Tileset)
{
    /// <summary>
    /// The cell <paramref name="local"/>, a point on its XY plane in its own units, is in; none for
    /// none, and for a Tilemap whose tiles are no size across.
    /// </summary>
    public (int X, int Y)? CellOf(Vector2? local) =>
        local is { } at && TileSize.X > 0f && TileSize.Y > 0f && float.IsFinite(at.X) && float.IsFinite(at.Y)
            ? ((int)MathF.Floor(at.X / TileSize.X), (int)MathF.Floor(at.Y / TileSize.Y))
            : null;

    /// <summary>Where the corners of the cells of <paramref name="area"/> are in the world: its bottom left, bottom right, top right and top left.</summary>
    public Vector3[] Corners(TileArea area) =>
        [CornerAt(area.Left, area.Bottom), CornerAt(area.Right + 1, area.Bottom), CornerAt(area.Right + 1, area.Top + 1), CornerAt(area.Left, area.Top + 1)];

    /// <summary>Where the bottom left corner of the cell at <paramref name="x"/>, <paramref name="y"/> is in the world.</summary>
    public Vector3 CornerAt(int x, int y) => World.Point(new Vector3(x * TileSize.X, y * TileSize.Y, 0f));
}

/// <summary>What the painting tools read of a Tilemap and change in it: the world in the editor, and a stand-in in a test.</summary>
public interface ITileSurface
{
    /// <summary>The Tilemap on <paramref name="entity"/>, or null where it carries none.</summary>
    TileTarget? Target(ulong entity);

    /// <summary>The Tilemap's tiles as its choice holds them: JSON text, what an undo puts back.</summary>
    string Tiles(TileTarget target);

    /// <summary>Gives the Tilemap back the tiles <paramref name="tiles"/>, as <see cref="Tiles"/> read them.</summary>
    void Restore(TileTarget target, string tiles);

    /// <summary>Puts each of <paramref name="tiles"/> in its cell.</summary>
    void Set(TileTarget target, IReadOnlyList<PlacedTile> tiles);

    /// <summary>What the cell at <paramref name="x"/>, <paramref name="y"/> holds.</summary>
    Tile At(TileTarget target, int x, int y);

    /// <summary>Every cell holding a tile, and its tile.</summary>
    IReadOnlyList<PlacedTile> All(TileTarget target);

    /// <summary>Fills the cells joined to the one at <paramref name="x"/>, <paramref name="y"/>, holding what it holds, with <paramref name="tile"/>: how many changed.</summary>
    int Fill(TileTarget target, int x, int y, Tile tile);
}

/// <summary>A world's Tilemaps, as the painting tools read and change them; see <see cref="WorldTilemaps"/>.</summary>
/// <param name="world">The world.</param>
public sealed class WorldTileSurface(World world) : ITileSurface
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Tilemap";

    /// <inheritdoc/>
    public TileTarget? Target(ulong entity)
    {
        if (world.ComponentByName(Component) is not { } id || world.LayoutOf(id) is not { } layout)
        {
            return null;
        }

        // The entity picked is still picked for a frame once it has gone: once another scene is opened, or
        // Stop takes away what was made while the game played.
        ComponentId[] carried;
        try
        {
            carried = world.ComponentsOf(entity);
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return null;
        }

        if (!Array.Exists(carried, each => each == id))
        {
            return null;
        }

        HandlePlacement[] placed = world.Placements([entity]);
        Affine where = placed.Length > 0 ? placed[0].World : Affine.Identity;
        ImageId tileset = world.Tilemaps.Tileset(entity);
        string path = tileset == default ? string.Empty : world.PathOf(tileset);
        return new TileTarget(entity, id, world.Tilemaps.TileSize(entity), where, path);
    }

    /// <inheritdoc/>
    public string Tiles(TileTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return world.ChoicesIn(target.Entity, target.Component).GetValueOrDefault(TilePainting.TilesChoice, "\"\"");
    }

    /// <inheritdoc/>
    public void Restore(TileTarget target, string tiles)
    {
        ArgumentNullException.ThrowIfNull(target);
        world.SetChoice(target.Entity, target.Component, TilePainting.TilesChoice, tiles);
    }

    /// <inheritdoc/>
    public void Set(TileTarget target, IReadOnlyList<PlacedTile> tiles)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(tiles);
        world.Tilemaps.SetTiles(target.Entity, [.. tiles]);
    }

    /// <inheritdoc/>
    public Tile At(TileTarget target, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(target);
        return world.Tilemaps.TileAt(target.Entity, x, y);
    }

    /// <inheritdoc/>
    public IReadOnlyList<PlacedTile> All(TileTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return world.Tilemaps.Tiles(target.Entity);
    }

    /// <inheritdoc/>
    public int Fill(TileTarget target, int x, int y, Tile tile)
    {
        ArgumentNullException.ThrowIfNull(target);
        return world.Tilemaps.Fill(target.Entity, x, y, tile);
    }
}

/// <summary>
/// The Scene panel's Tilemap tools (Select, Paint, Rectangle, Fill, Erase and Pick) and the brush they
/// lay, chosen in the Tile Palette.
/// </summary>
/// <remarks>
/// <para>
/// Offered while a Tilemap is selected, after the Move, Rotate, Scale and Rect tools, on S, B, U, G, D
/// and I. While one is chosen, a press in the Scene panel paints instead of selecting, and the
/// transform tools draw no handle. Choosing a transform tool, or deselecting the Tilemap, ends
/// painting.
/// </para>
/// <para>
/// A stroke is one undo step: tiles are laid as the pointer moves, and the Tilemap's tiles before and
/// after are one change of its <c>tiles</c> choice, restored whole by undo. Escape during a stroke
/// restores them.
/// </para>
/// <para>
/// Select selects cells, empty or not, kept while it is chosen and the Tilemap selected; Ctrl+A
/// selects every cell with a tile. Dragging from a selected cell moves their tiles, laid over what is
/// there and restoring what was there as they pass, as one undo step. Delete removes them, Ctrl+C
/// picks them up as the brush, Ctrl+X does both, Ctrl+V switches to Paint with the brush, and the Tile
/// Palette's flips mirror them. Undoing or redoing a move or flip selects the cells where they were.
/// </para>
/// </remarks>
public sealed class TilePainting
{
    /// <summary>Where a Tilemap keeps its tiles among its choices.</summary>
    public const string TilesChoice = "tiles";

    private readonly HashSet<(int X, int Y)> _selected = [];

    /// <summary>The cells picked before and after each move and flip, by the change; see <see cref="Replayed"/>.</summary>
    private readonly ConditionalWeakTable<Change, Picks> _picks = new();
    private Stroke? _stroke;

    /// <summary>The tool chosen; none while the transform tools are.</summary>
    public TileTool Tool { get; private set; }

    /// <summary>What Paint, Rectangle and Fill lay.</summary>
    public TileBrush Brush { get; private set; } = TileBrush.Empty;

    /// <summary>The picked Tilemap, or none: the tools are offered only while there is one.</summary>
    public TileTarget? Target { get; private set; }

    /// <summary>The cell under the pointer, or none.</summary>
    public (int X, int Y)? Hover { get; private set; }

    /// <summary>Whether a tool is chosen and a Tilemap picked: a press in the Scene panel paints.</summary>
    public bool Active => Tool != TileTool.None && Target is not null;

    /// <summary>Whether a stroke goes on: the button held since a press that painted.</summary>
    public bool Painting => _stroke is not null;

    /// <summary>Raised as a tool is chosen, so the Tile Palette is shown to pick a brush from.</summary>
    public event Action? Chosen;

    /// <summary>
    /// The cells Select has picked, empty or not; where a drag is moving them, where they are now.
    /// None while another tool is chosen.
    /// </summary>
    public IReadOnlyCollection<(int X, int Y)> Selected =>
        _stroke is { Moving: true } stroke
            ? [.. _selected.Select(cell => (cell.X + stroke.Last.X - stroke.From.X, cell.Y + stroke.Last.Y - stroke.From.Y))]
            : _selected;

    /// <summary>Whether Select has picked any cell.</summary>
    public bool HasSelection => _selected.Count > 0;

    /// <summary>Chooses <paramref name="tool"/>, or none; not while a stroke goes on. Another than Select lets go of the cells it picked.</summary>
    public void Choose(TileTool tool)
    {
        if (_stroke is not null || tool == Tool)
        {
            return;
        }

        Tool = tool;
        if (tool != TileTool.Select)
        {
            _selected.Clear();
        }

        if (tool != TileTool.None)
        {
            Chosen?.Invoke();
        }
    }

    /// <summary>Gives the tools <paramref name="brush"/> to lay.</summary>
    public void SetBrush(TileBrush brush)
    {
        ArgumentNullException.ThrowIfNull(brush);
        Brush = brush;
    }

    /// <summary>Mirrors the brush across, or with <paramref name="up"/> up, each of its tiles flipped too.</summary>
    public void Flip(bool up) => SetBrush(up ? Brush.FlippedY() : Brush.FlippedX());

    /// <summary>
    /// Follows what is picked, <paramref name="target"/> the Tilemap or none, as each frame finds it;
    /// a stroke going on keeps the Tilemap it started on.
    /// </summary>
    public void Follow(TileTarget? target)
    {
        if (_stroke is null)
        {
            // The cells picked are the Tilemap's they were picked on.
            if (target?.Entity != Target?.Entity)
            {
                _selected.Clear();
            }

            Target = target;
        }

        if (Target is null)
        {
            Hover = null;
        }
    }

    /// <summary>Says <paramref name="cell"/> is under the pointer, or none is.</summary>
    public void Point((int X, int Y)? cell) => Hover = Target is null ? null : cell;

    /// <summary>
    /// A press on <paramref name="cell"/>: Paint lays the brush, Erase takes its tile away, Fill fills
    /// what is joined to it, Rectangle and Pick start their rectangle; Select starts moving the cells
    /// it picked where <paramref name="cell"/> is one of them and <paramref name="mode"/> replaces
    /// them, and its rectangle otherwise. False where no tool is chosen, or no Tilemap picked.
    /// </summary>
    public bool Begin((int X, int Y) cell, ITileSurface surface, TileSelectMode mode = TileSelectMode.Replace)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (!Active || Target is not { } target)
        {
            return false;
        }

        _stroke = new Stroke(target, Tool, surface.Tiles(target), cell) { Mode = mode };
        Hover = cell;
        switch (Tool)
        {
            case TileTool.Paint:
                surface.Set(target, [.. Brush.At(cell.X, cell.Y)]);
                break;
            case TileTool.Erase:
                surface.Set(target, [new PlacedTile(cell.X, cell.Y, Tile.None)]);
                break;
            case TileTool.Fill when !Brush.IsEmpty:
                surface.Fill(target, cell.X, cell.Y, Brush.First);
                break;
            case TileTool.Select when mode == TileSelectMode.Replace && _selected.Contains(cell):
                // Taken up, and laid where they were until the pointer moves.
                _stroke.Moving = true;
                _stroke.Lifted = [.. _selected
                    .Select(each => new PlacedTile(each.X, each.Y, surface.At(target, each.X, each.Y)))
                    .Where(each => !each.Tile.IsNone)];
                surface.Set(target, [.. _stroke.Lifted.Select(each => each with { Tile = Tile.None })]);
                Lay(_stroke, surface);
                break;
        }

        return true;
    }

    /// <summary>
    /// The pointer held on to <paramref name="cell"/>: Paint lays the brush and Erase takes tiles away
    /// at every cell on the way from the last, so a quick drag leaves no gap; Rectangle and Pick
    /// stretch their rectangle to it.
    /// </summary>
    public void DragTo((int X, int Y) cell, ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not { } stroke || stroke.Last == cell)
        {
            return;
        }

        Hover = cell;
        IReadOnlyList<(int X, int Y)> way = Cells(stroke.Last, cell);
        stroke.Last = cell;
        switch (stroke.Tool)
        {
            case TileTool.Paint when !Brush.IsEmpty:
                surface.Set(stroke.Target, [.. way.Skip(1).SelectMany(each => Brush.At(each.X, each.Y))]);
                break;
            case TileTool.Erase:
                surface.Set(stroke.Target, [.. way.Skip(1).Select(each => new PlacedTile(each.X, each.Y, Tile.None))]);
                break;
            case TileTool.Select when stroke.Moving:
                // What the tiles covered put back, and the tiles laid where the pointer is now.
                surface.Set(stroke.Target, stroke.Under);
                Lay(stroke, surface);
                break;
        }
    }

    /// <summary>
    /// Lays a moving stroke's tiles taken up where the pointer has moved them, keeping what each cell
    /// they cover held to put back.
    /// </summary>
    private static void Lay(Stroke stroke, ITileSurface surface)
    {
        int byX = stroke.Last.X - stroke.From.X;
        int byY = stroke.Last.Y - stroke.From.Y;
        PlacedTile[] moved = [.. stroke.Lifted.Select(each => each with { X = each.X + byX, Y = each.Y + byY })];
        stroke.Under = [.. moved.Select(each => each with { Tile = surface.At(stroke.Target, each.X, each.Y) })];
        surface.Set(stroke.Target, moved);
    }

    /// <summary>
    /// The button let go of: Rectangle fills its rectangle, Pick takes its rectangle's tiles up as the
    /// brush and chooses Paint, and Select picks its rectangle's cells as its mode says, or has the
    /// cells it moved picked where they are now. The change the stroke made, one step of the undo,
    /// or null where it made none.
    /// </summary>
    public Change? End(ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not { } stroke)
        {
            return null;
        }

        IReadOnlyCollection<(int X, int Y)> moved = Selected;
        (int X, int Y)[] were = [.. _selected];
        _stroke = null;
        TileArea area = TileArea.Between(stroke.From, stroke.Last);
        switch (stroke.Tool)
        {
            case TileTool.Rectangle:
                surface.Set(stroke.Target, [.. Brush.Over(area)]);
                break;
            case TileTool.Pick:
                if (Picked(stroke.Target, area, surface) is { IsEmpty: false } picked)
                {
                    SetBrush(picked);
                    Tool = TileTool.Paint;
                }

                return null;
            case TileTool.Select when stroke.Moving:
                _selected.Clear();
                _selected.UnionWith(moved);
                break;
            case TileTool.Select:
                Mark(area, stroke.Mode);
                return null;
        }

        string after = surface.Tiles(stroke.Target);
        if (JsonText.Same.Equals(stroke.Before, after))
        {
            return null;
        }

        var change = new ChoiceChange(stroke.Target.Entity, stroke.Target.Component, TilesChoice, stroke.Before, after, NameOf(stroke.Tool));
        return stroke.Moving ? Remember(change, were) : change;
    }

    /// <summary>Puts the Tilemap's tiles back as they were before the stroke going on, which ends; Escape.</summary>
    public void Cancel(ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not { } stroke)
        {
            return;
        }

        _stroke = null;
        if (!JsonText.Same.Equals(stroke.Before, surface.Tiles(stroke.Target)))
        {
            surface.Restore(stroke.Target, stroke.Before);
        }
    }

    /// <summary>
    /// Takes the tile in <paramref name="cell"/> of the picked Tilemap up as the brush: a right-click
    /// with a tool chosen. False where it holds none, or no Tilemap is picked.
    /// </summary>
    public bool PickAt((int X, int Y) cell, ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (Target is not { } target || _stroke is not null || Picked(target, new TileArea(cell.X, cell.Y, cell.X, cell.Y), surface) is not { IsEmpty: false } picked)
        {
            return false;
        }

        SetBrush(picked);
        if (Tool is TileTool.Erase or TileTool.Pick)
        {
            Tool = TileTool.Paint;
        }

        return true;
    }

    /// <summary>
    /// The rectangle of cells drawn round what a press would take or a stroke takes: the brush's
    /// cells under the pointer for Paint, the rectangle dragged for Rectangle, Pick and Select, and
    /// the cell under the pointer otherwise; none with no cell under the pointer, and none while
    /// Select's cells move, which <see cref="SelectionEdges"/> draws.
    /// </summary>
    public TileArea? Outline
    {
        get
        {
            if (_stroke is { Tool: TileTool.Rectangle or TileTool.Pick } or { Tool: TileTool.Select, Moving: false })
            {
                return TileArea.Between(_stroke.From, _stroke.Last);
            }

            if (!Active || Hover is not { } at || _stroke is { Moving: true })
            {
                return null;
            }

            return Tool == TileTool.Paint && !Brush.IsEmpty
                ? new TileArea(at.X, at.Y, at.X + Brush.Width - 1, at.Y + Brush.Height - 1)
                : new TileArea(at.X, at.Y, at.X, at.Y);
        }
    }

    /// <summary>
    /// The tiles a press would lay, drawn faint where they would go: the brush under the pointer for
    /// Paint, and over the rectangle dragged for Rectangle; none otherwise.
    /// </summary>
    public IReadOnlyList<PlacedTile> Ghosts
    {
        get
        {
            if (_stroke is { Tool: TileTool.Rectangle } stroke)
            {
                return [.. Brush.Over(TileArea.Between(stroke.From, stroke.Last))];
            }

            return Active && _stroke is null && Hover is { } at && Tool is TileTool.Paint or TileTool.Rectangle
                ? [.. Brush.At(at.X, at.Y)]
                : [];
        }
    }

    /// <summary>Whether what is outlined is taken away: the Erase tool's.</summary>
    public bool Erasing => (_stroke?.Tool ?? Tool) == TileTool.Erase;

    /// <summary>What an undo calls a stroke of <paramref name="tool"/>.</summary>
    public static string NameOf(TileTool tool) => tool switch
    {
        TileTool.Erase => "erase tiles",
        TileTool.Fill => "fill tiles",
        TileTool.Rectangle => "paint a rectangle of tiles",
        TileTool.Select => "move tiles",
        _ => "paint tiles",
    };

    /// <summary>
    /// The sides of the cells Select has picked that no other picked cell shares, each from one corner
    /// of a cell to the next, as cells' bottom left corners: the line drawn round them.
    /// </summary>
    public IReadOnlyList<((int X, int Y) From, (int X, int Y) To)> SelectionEdges
    {
        get
        {
            IReadOnlyCollection<(int X, int Y)> cells = Selected;
            var picked = cells as HashSet<(int X, int Y)> ?? [.. cells];
            var edges = new List<((int X, int Y) From, (int X, int Y) To)>();
            foreach ((int x, int y) in picked)
            {
                if (!picked.Contains((x - 1, y)))
                {
                    edges.Add(((x, y), (x, y + 1)));
                }

                if (!picked.Contains((x + 1, y)))
                {
                    edges.Add(((x + 1, y), (x + 1, y + 1)));
                }

                if (!picked.Contains((x, y - 1)))
                {
                    edges.Add(((x, y), (x + 1, y)));
                }

                if (!picked.Contains((x, y + 1)))
                {
                    edges.Add(((x, y + 1), (x + 1, y + 1)));
                }
            }

            return edges;
        }
    }

    /// <summary>Lets go of the cells Select has picked; Escape. False where it had picked none.</summary>
    public bool ClearSelection()
    {
        if (_stroke is not null || _selected.Count == 0)
        {
            return false;
        }

        _selected.Clear();
        return true;
    }

    /// <summary>
    /// Takes the tiles of the cells Select has picked away, which stay picked: Delete. The change,
    /// one step of the undo, or null where they held none.
    /// </summary>
    public Change? DeleteSelected(ITileSurface surface) => TakeSelected(surface, "delete tiles");

    /// <summary>Takes the tiles of the cells Select has picked away: the change, named <paramref name="name"/>, or null where they held none.</summary>
    private ChoiceChange? TakeSelected(ITileSurface surface, string name)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not null || Target is not { } target || _selected.Count == 0)
        {
            return null;
        }

        string before = surface.Tiles(target);
        surface.Set(target, [.. _selected.Select(cell => new PlacedTile(cell.X, cell.Y, Tile.None))]);
        string after = surface.Tiles(target);
        return JsonText.Same.Equals(before, after) ? null : new ChoiceChange(target.Entity, target.Component, TilesChoice, before, after, name);
    }

    /// <summary>
    /// Takes the tiles of the cells Select has picked up as the brush, placed as they are, its bottom
    /// left the bottom left of the cells: Ctrl+C. False where they hold none.
    /// </summary>
    public bool CopySelected(ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not null || Target is not { } target || _selected.Count == 0)
        {
            return false;
        }

        TileBrush picked = Picked(target, Round(_selected), surface, _selected);
        if (picked.IsEmpty)
        {
            return false;
        }

        SetBrush(picked);
        return true;
    }

    /// <summary>
    /// Takes the tiles of the cells Select has picked up as the brush and away: Ctrl+X. The change,
    /// one step of the undo, or null where they held none.
    /// </summary>
    public Change? CutSelected(ITileSurface surface) =>
        CopySelected(surface) ? TakeSelected(surface, "cut tiles") : null;

    /// <summary>Picks every cell of the Tilemap holding a tile: Ctrl+A. False where none does.</summary>
    public bool SelectAll(ITileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not null || Target is not { } target || surface.All(target) is not { Count: > 0 } all)
        {
            return false;
        }

        _selected.Clear();
        _selected.UnionWith(all.Select(each => (each.X, each.Y)));
        return true;
    }

    /// <summary>
    /// Mirrors the tiles of the cells Select has picked across, or with <paramref name="up"/> up,
    /// within the rectangle round the cells, each tile flipped too, and picks the cells where they
    /// are now: the Tile Palette's flips while cells are picked. The change, one step of the undo, or
    /// null where they hold none.
    /// </summary>
    public Change? FlipSelected(ITileSurface surface, bool up)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (_stroke is not null || Target is not { } target || _selected.Count == 0)
        {
            return null;
        }

        (int X, int Y)[] picked = [.. _selected];
        PlacedTile[] lifted = [.. picked
            .Select(cell => new PlacedTile(cell.X, cell.Y, surface.At(target, cell.X, cell.Y)))
            .Where(each => !each.Tile.IsNone)];
        if (lifted.Length == 0)
        {
            return null;
        }

        TileArea area = Round(picked);
        (int X, int Y) Mirrored((int X, int Y) cell) =>
            up ? (cell.X, area.Bottom + area.Top - cell.Y) : (area.Left + area.Right - cell.X, cell.Y);

        string before = surface.Tiles(target);
        surface.Set(target, [
            .. lifted.Select(each => each with { Tile = Tile.None }),
            .. lifted.Select(each =>
            {
                (int x, int y) = Mirrored((each.X, each.Y));
                return new PlacedTile(x, y, up ? each.Tile with { FlipY = !each.Tile.FlipY } : each.Tile with { FlipX = !each.Tile.FlipX });
            }),
        ]);
        _selected.Clear();
        _selected.UnionWith(picked.Select(Mirrored));
        return Remember(new ChoiceChange(target.Entity, target.Component, TilesChoice, before, surface.Tiles(target), "flip tiles"), picked);
    }

    /// <summary>
    /// <paramref name="change"/> undone, or with <paramref name="forward"/> done again: where Select
    /// made it moving or flipping tiles, the cells it had picked before it, or after it, are picked
    /// again, while Select is chosen for its Tilemap.
    /// </summary>
    public void Replayed(Change change, bool forward)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_stroke is null && Tool == TileTool.Select && _picks.TryGetValue(change, out Picks? picks) && Target?.Entity == picks.Entity)
        {
            _selected.Clear();
            _selected.UnionWith(forward ? picks.After : picks.Before);
        }
    }

    /// <summary>Keeps the cells picked before <paramref name="change"/>, <paramref name="before"/>, and those picked now, for an undo or a redo to pick again; the change.</summary>
    private ChoiceChange Remember(ChoiceChange change, (int X, int Y)[] before)
    {
        _picks.AddOrUpdate(change, new Picks(change.Entity, before, [.. _selected]));
        return change;
    }

    /// <summary>The smallest rectangle round <paramref name="cells"/>, which are some.</summary>
    private static TileArea Round(IReadOnlyCollection<(int X, int Y)> cells) =>
        new(cells.Min(cell => cell.X), cells.Min(cell => cell.Y), cells.Max(cell => cell.X), cells.Max(cell => cell.Y));

    /// <summary>Chooses Paint to lay the brush where the pointer is: Ctrl+V. False where the brush holds no tile.</summary>
    public bool PasteBrush()
    {
        if (_stroke is not null || Target is null || Brush.IsEmpty)
        {
            return false;
        }

        Choose(TileTool.Paint);
        return true;
    }

    /// <summary>Picks the cells of <paramref name="area"/> as <paramref name="mode"/> says: Select's rectangle let go of.</summary>
    private void Mark(TileArea area, TileSelectMode mode)
    {
        if (mode == TileSelectMode.Replace)
        {
            _selected.Clear();
        }

        for (int y = area.Bottom; y <= area.Top; y++)
        {
            for (int x = area.Left; x <= area.Right; x++)
            {
                if (mode == TileSelectMode.Remove)
                {
                    _selected.Remove((x, y));
                }
                else
                {
                    _selected.Add((x, y));
                }
            }
        }
    }

    /// <summary>The cells from <paramref name="from"/> to <paramref name="to"/>, both among them, each beside or across a corner from the last.</summary>
    public static IReadOnlyList<(int X, int Y)> Cells((int X, int Y) from, (int X, int Y) to)
    {
        var cells = new List<(int X, int Y)>();
        int dx = Math.Abs(to.X - from.X);
        int dy = -Math.Abs(to.Y - from.Y);
        int stepX = from.X < to.X ? 1 : -1;
        int stepY = from.Y < to.Y ? 1 : -1;
        int error = dx + dy;
        (int x, int y) = from;
        while (true)
        {
            cells.Add((x, y));
            if ((x, y) == to)
            {
                return cells;
            }

            int twice = 2 * error;
            if (twice >= dy)
            {
                error += dy;
                x += stepX;
            }

            if (twice <= dx)
            {
                error += dx;
                y += stepY;
            }
        }
    }

    /// <summary>
    /// The tiles of <paramref name="area"/> of a Tilemap, of its cells among <paramref name="only"/>
    /// where it is given, as a brush, its bottom left the area's; its empty cells left out.
    /// </summary>
    private static TileBrush Picked(TileTarget target, TileArea area, ITileSurface surface, IReadOnlySet<(int X, int Y)>? only = null)
    {
        var tiles = new List<BrushTile>();
        for (int y = area.Bottom; y <= area.Top; y++)
        {
            for (int x = area.Left; x <= area.Right; x++)
            {
                Tile tile = only is null || only.Contains((x, y)) ? surface.At(target, x, y) : Tile.None;
                if (!tile.IsNone)
                {
                    tiles.Add(new BrushTile(x - area.Left, y - area.Bottom, tile));
                }
            }
        }

        return tiles.Count == 0 ? TileBrush.Empty : new TileBrush(area.Width, area.Height, tiles);
    }

    /// <summary>The cells Select picked on a Tilemap before a change it made, and after.</summary>
    private sealed record Picks(ulong Entity, (int X, int Y)[] Before, (int X, int Y)[] After);

    /// <summary>
    /// A stroke going on: the Tilemap, the tool, its tiles before, and the cells it started on and is
    /// on; for Select, what its rectangle does, or whether it moves the cells picked, the tiles it
    /// took up and what the cells they cover now held.
    /// </summary>
    private sealed class Stroke(TileTarget target, TileTool tool, string before, (int X, int Y) from)
    {
        public TileTarget Target { get; } = target;

        public TileTool Tool { get; } = tool;

        public string Before { get; } = before;

        public (int X, int Y) From { get; } = from;

        public (int X, int Y) Last { get; set; } = from;

        public TileSelectMode Mode { get; init; }

        public bool Moving { get; set; }

        public IReadOnlyList<PlacedTile> Lifted { get; set; } = [];

        public IReadOnlyList<PlacedTile> Under { get; set; } = [];
    }
}
