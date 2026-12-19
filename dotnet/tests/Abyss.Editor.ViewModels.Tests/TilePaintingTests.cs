using System.Numerics;
using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Painting a Tilemap: the Scene panel's Paint, Rectangle, Fill, Erase and Pick tools laying their
/// brush, each stroke one step of the undo and Escape putting it back; the brush picked in the Tile
/// Palette as a block and flipped; and a Tilemap made from the 2D Object menu, its section, and
/// painted in a world and undone.
/// </summary>
public sealed class TilePaintingTests : IDisposable
{
    private static readonly Tile Grass = new(0x11);
    private static readonly Tile Dirt = new(0x22);
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>The engine's thread as a test needs it: what is posted, done at once.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>A Tilemap's cells in memory, its tiles written as the cells in order, as the tools read and change one.</summary>
    private sealed class Surface : ITileSurface
    {
        public Dictionary<(int X, int Y), Tile> Cells { get; } = [];

        public TileTarget Map { get; } = new(7, new ComponentId(3), new Vector2(0.5f, 0.5f), Affine.Identity, "sprites/tiles.png");

        public List<(int X, int Y, Tile Tile)> Filled { get; } = [];

        public TileTarget? Target(ulong entity) => entity == Map.Entity ? Map : null;

        public string Tiles(TileTarget target) =>
            JsonSerializer.Serialize(string.Join(';', Cells.OrderBy(cell => cell.Key).Select(cell => $"{cell.Key.X},{cell.Key.Y}={cell.Value.Slice:x}{(cell.Value.FlipX ? "x" : "")}{(cell.Value.FlipY ? "y" : "")}")));

        public void Restore(TileTarget target, string tiles)
        {
            Cells.Clear();
            foreach (string cell in JsonSerializer.Deserialize<string>(tiles)!.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = cell.Split('=');
                string[] at = parts[0].Split(',');
                string held = parts[1].TrimEnd('x', 'y');
                Cells[(int.Parse(at[0]), int.Parse(at[1]))] = new Tile(Convert.ToUInt64(held, 16), parts[1].Contains('x'), parts[1].EndsWith('y'));
            }
        }

        public void Set(TileTarget target, IReadOnlyList<PlacedTile> tiles)
        {
            foreach (PlacedTile tile in tiles)
            {
                if (tile.Tile.IsNone)
                {
                    Cells.Remove((tile.X, tile.Y));
                }
                else
                {
                    Cells[(tile.X, tile.Y)] = tile.Tile;
                }
            }
        }

        public Tile At(TileTarget target, int x, int y) => Cells.GetValueOrDefault((x, y));

        public IReadOnlyList<PlacedTile> All(TileTarget target) => [.. Cells.Select(cell => new PlacedTile(cell.Key.X, cell.Key.Y, cell.Value))];

        public int Fill(TileTarget target, int x, int y, Tile tile)
        {
            Filled.Add((x, y, tile));
            Cells[(x, y)] = tile;
            return 1;
        }
    }

    /// <summary>The tools painting the stand-in's Tilemap with <paramref name="brush"/>, <paramref name="tool"/> chosen.</summary>
    private static (TilePainting Painting, Surface Surface) Painting(TileTool tool, TileBrush brush)
    {
        var surface = new Surface();
        var painting = new TilePainting();
        painting.Follow(surface.Map);
        painting.SetBrush(brush);
        painting.Choose(tool);
        return (painting, surface);
    }

    /// <summary>
    /// Paint lays the brush where it is pressed and at every cell a quick drag passes, leaving no
    /// gap; let go of, the stroke is one change of the Tilemap's tiles from what they were, which a
    /// stroke that changed nothing is not.
    /// </summary>
    [Fact]
    public void PaintLaysTheBrushAllTheWay()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Paint, TileBrush.Of(Grass));
        string before = surface.Tiles(surface.Map);
        Assert.True(painting.Begin((0, 0), surface));
        Assert.True(painting.Painting);
        painting.DragTo((5, 2), surface);
        Assert.Equal(6, surface.Cells.Count);
        Assert.All(TilePainting.Cells((0, 0), (5, 2)), cell => Assert.Equal(Grass, surface.Cells[cell]));

        ChoiceChange change = Assert.IsType<ChoiceChange>(painting.End(surface));
        Assert.False(painting.Painting);
        Assert.Equal((surface.Map.Entity, surface.Map.Component, TilePainting.TilesChoice), (change.Entity, change.Component, change.Path));
        Assert.Equal((before, surface.Tiles(surface.Map)), (change.Before, change.After));
        Assert.Equal("paint tiles", change.Name);

        // Over what is there already, nothing changes, and nothing is kept for the undo.
        Assert.True(painting.Begin((0, 0), surface));
        Assert.Null(painting.End(surface));
    }

    /// <summary>The cells of a line from one to another, each beside or across a corner from the last, both ends among them.</summary>
    [Fact]
    public void ALineOfCellsLeavesNoGap()
    {
        Assert.Equal([(0, 0), (1, 0), (2, 1), (3, 1)], TilePainting.Cells((0, 0), (3, 1)));
        Assert.Equal([(2, 2)], TilePainting.Cells((2, 2), (2, 2)));
        Assert.Equal([(0, 0), (-1, -1), (-2, -2)], TilePainting.Cells((0, 0), (-2, -2)));
        Assert.Equal([(0, 3), (0, 2), (0, 1)], TilePainting.Cells((0, 3), (0, 1)));
    }

    /// <summary>
    /// A block laid with its bottom left on the cell, its empty cells leaving what is there; flipped
    /// across, it is mirrored and each tile flipped, and flipped up likewise.
    /// </summary>
    [Fact]
    public void ABlockIsLaidAndFlipped()
    {
        var block = new TileBrush(2, 2, [new BrushTile(0, 0, Grass), new BrushTile(1, 1, Dirt)]);
        (TilePainting painting, Surface surface) = Painting(TileTool.Paint, block);
        surface.Cells[(4, 3)] = Dirt;
        painting.Begin((3, 2), surface);
        painting.End(surface);
        Assert.Equal(Grass, surface.Cells[(3, 2)]);
        Assert.Equal(Dirt, surface.Cells[(4, 3)]);
        Assert.False(surface.Cells.ContainsKey((4, 2)));

        painting.Flip(up: false);
        Assert.Equal([new BrushTile(1, 0, Grass with { FlipX = true }), new BrushTile(0, 1, Dirt with { FlipX = true })], painting.Brush.Tiles);
        painting.Flip(up: true);
        Assert.Equal([new BrushTile(1, 1, new Tile(0x11, true, true)), new BrushTile(0, 0, new Tile(0x22, true, true))], painting.Brush.Tiles);
    }

    /// <summary>
    /// Rectangle lays nothing until it is let go of, its rectangle and the brush repeated over it
    /// drawn meanwhile; then the brush over every cell of it, from its bottom left corner.
    /// </summary>
    [Fact]
    public void RectangleRepeatsTheBrushOverWhatIsDragged()
    {
        var block = new TileBrush(2, 1, [new BrushTile(0, 0, Grass), new BrushTile(1, 0, Dirt)]);
        (TilePainting painting, Surface surface) = Painting(TileTool.Rectangle, block);
        painting.Begin((3, 1), surface);
        painting.DragTo((0, 0), surface);
        Assert.Empty(surface.Cells);
        Assert.Equal(new TileArea(0, 0, 3, 1), painting.Outline);
        Assert.Equal(8, painting.Ghosts.Count);

        Assert.Equal("paint a rectangle of tiles", Assert.IsType<ChoiceChange>(painting.End(surface)).Name);
        Assert.Equal(8, surface.Cells.Count);
        Assert.Equal([Grass, Dirt, Grass, Dirt], Enumerable.Range(0, 4).Select(x => surface.Cells[(x, 1)]));
    }

    /// <summary>Erase takes the tile away where it is pressed and at every cell a drag passes, outlined red; Fill fills from the cell pressed with the brush's tile.</summary>
    [Fact]
    public void EraseTakesTilesAwayAndFillFills()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Erase, TileBrush.Of(Grass));
        for (int x = 0; x < 5; x++)
        {
            surface.Cells[(x, 0)] = Dirt;
        }

        painting.Point((1, 0));
        Assert.True(painting.Erasing);
        Assert.Equal(new TileArea(1, 0, 1, 0), painting.Outline);
        Assert.Empty(painting.Ghosts);
        painting.Begin((1, 0), surface);
        painting.DragTo((3, 0), surface);
        Assert.Equal("erase tiles", Assert.IsType<ChoiceChange>(painting.End(surface)).Name);
        Assert.Equal([(0, 0), (4, 0)], surface.Cells.Keys.Order());

        painting.Choose(TileTool.Fill);
        painting.Begin((2, 0), surface);
        Assert.Equal("fill tiles", Assert.IsType<ChoiceChange>(painting.End(surface)).Name);
        Assert.Equal([(2, 0, Grass)], surface.Filled);
    }

    /// <summary>
    /// Pick takes up the tiles of the rectangle dragged as the brush, its empty cells left out, and
    /// chooses Paint, changing no tile; a right-click picks the one tile under the pointer, and an
    /// empty cell picks nothing.
    /// </summary>
    [Fact]
    public void PickTakesTilesUpAsTheBrush()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Pick, TileBrush.Empty);
        surface.Cells[(5, 5)] = Grass;
        surface.Cells[(6, 6)] = Dirt;
        painting.Begin((6, 6), surface);
        painting.DragTo((5, 5), surface);
        Assert.Null(painting.End(surface));
        Assert.Equal(TileTool.Paint, painting.Tool);
        Assert.Equal((2, 2), (painting.Brush.Width, painting.Brush.Height));
        Assert.Equal([new BrushTile(0, 0, Grass), new BrushTile(1, 1, Dirt)], painting.Brush.Tiles);

        Assert.True(painting.PickAt((6, 6), surface));
        Assert.Equal(TileBrush.Of(Dirt).Tiles, painting.Brush.Tiles);
        Assert.False(painting.PickAt((9, 9), surface));
        Assert.Equal(Dirt, painting.Brush.First);
    }

    /// <summary>
    /// Escape during a stroke puts the tiles back as they were; while a stroke goes on, another tool
    /// is not chosen and the Tilemap it paints stays the one it started on.
    /// </summary>
    [Fact]
    public void EscapePutsAStrokeBack()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Paint, TileBrush.Of(Grass));
        surface.Cells[(9, 9)] = Dirt;
        painting.Begin((0, 0), surface);
        painting.DragTo((2, 0), surface);
        painting.Choose(TileTool.Erase);
        painting.Follow(null);
        Assert.Equal((TileTool.Paint, surface.Map), (painting.Tool, painting.Target));

        painting.Cancel(surface);
        Assert.False(painting.Painting);
        Assert.Equal([(9, 9)], surface.Cells.Keys);
        Assert.Null(painting.End(surface));
    }

    /// <summary>
    /// Select picks the cells of a rectangle dragged, empty or not, Shift adding a rectangle and Ctrl
    /// taking one away, a click picking one cell alone; drawn round by the sides no other picked cell
    /// shares; and let go of by Escape.
    /// </summary>
    [Fact]
    public void SelectPicksRectanglesOfCells()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Select, TileBrush.Empty);
        Assert.True(painting.Begin((0, 0), surface));
        painting.DragTo((1, 1), surface);
        Assert.Equal(new TileArea(0, 0, 1, 1), painting.Outline);
        Assert.Null(painting.End(surface));
        Assert.Equal([(0, 0), (0, 1), (1, 0), (1, 1)], painting.Selected.Order());
        Assert.Equal(8, painting.SelectionEdges.Count);
        Assert.Contains(((2, 0), (2, 1)), painting.SelectionEdges);
        Assert.DoesNotContain(((1, 0), (1, 1)), painting.SelectionEdges);

        painting.Begin((3, 0), surface, TileSelectMode.Add);
        painting.End(surface);
        painting.Begin((1, 1), surface, TileSelectMode.Remove);
        painting.End(surface);
        Assert.Equal([(0, 0), (0, 1), (1, 0), (3, 0)], painting.Selected.Order());

        painting.Begin((5, 5), surface);
        painting.End(surface);
        Assert.Equal([(5, 5)], painting.Selected);
        Assert.True(painting.ClearSelection());
        Assert.False(painting.HasSelection);
        Assert.False(painting.ClearSelection());
        Assert.Empty(surface.Cells);
    }

    /// <summary>
    /// A drag from a picked cell moves the picked cells' tiles, laid over what is there as the pointer
    /// goes and what was there put back as it goes on; let go of, one step of the undo, and the cells
    /// picked where they are now. Escape puts them back, and a press that moves nothing changes
    /// nothing.
    /// </summary>
    [Fact]
    public void SelectMovesTheTilesOfTheCellsPicked()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Select, TileBrush.Empty);
        surface.Cells[(0, 0)] = Grass;
        surface.Cells[(1, 0)] = Dirt;
        surface.Cells[(3, 0)] = Dirt;
        painting.Begin((0, 0), surface);
        painting.DragTo((1, 0), surface);
        painting.End(surface);
        string before = surface.Tiles(surface.Map);

        Assert.True(painting.Begin((1, 0), surface));
        painting.DragTo((3, 0), surface);
        Assert.Equal([(2, 0), (3, 0)], surface.Cells.Keys.Order());
        Assert.Equal((Grass, Dirt), (surface.Cells[(2, 0)], surface.Cells[(3, 0)]));
        Assert.Equal([(2, 0), (3, 0)], painting.Selected.Order());
        Assert.Null(painting.Outline);

        // On past the dirt it covered, which is put back.
        painting.DragTo((4, 0), surface);
        Assert.Equal([(3, 0), (4, 0)], surface.Cells.Keys.Order());
        Assert.Equal((Grass, Dirt), (surface.Cells[(3, 0)], surface.Cells[(4, 0)]));
        ChoiceChange moved = Assert.IsType<ChoiceChange>(painting.End(surface));
        Assert.Equal(("move tiles", before, surface.Tiles(surface.Map)), (moved.Name, moved.Before, moved.After));
        Assert.Equal([(3, 0), (4, 0)], painting.Selected.Order());

        string after = surface.Tiles(surface.Map);
        painting.Begin((3, 0), surface);
        painting.DragTo((3, 2), surface);
        painting.Cancel(surface);
        Assert.Equal(after, surface.Tiles(surface.Map));
        Assert.Equal([(3, 0), (4, 0)], painting.Selected.Order());

        painting.Begin((4, 0), surface);
        Assert.Null(painting.End(surface));
        Assert.Equal(after, surface.Tiles(surface.Map));
    }

    /// <summary>
    /// Delete takes the picked cells' tiles away, keeping them picked; Ctrl+C takes them up as the
    /// brush, placed as they are; Ctrl+X does both; Ctrl+V chooses Paint to lay it. Another tool, or
    /// another Tilemap picked, lets go of the cells.
    /// </summary>
    [Fact]
    public void TheCellsPickedAreDeletedCopiedCutAndPasted()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Select, TileBrush.Empty);
        surface.Cells[(0, 0)] = Grass;
        surface.Cells[(1, 1)] = Dirt;
        surface.Cells[(5, 5)] = Dirt;
        painting.Begin((0, 0), surface);
        painting.DragTo((1, 1), surface);
        painting.End(surface);

        Assert.True(painting.CopySelected(surface));
        Assert.Equal((2, 2), (painting.Brush.Width, painting.Brush.Height));
        Assert.Equal([new BrushTile(0, 0, Grass), new BrushTile(1, 1, Dirt)], painting.Brush.Tiles);
        Assert.Equal(3, surface.Cells.Count);

        ChoiceChange deleted = Assert.IsType<ChoiceChange>(painting.DeleteSelected(surface));
        Assert.Equal("delete tiles", deleted.Name);
        Assert.Equal([(5, 5)], surface.Cells.Keys);
        Assert.True(painting.HasSelection);
        Assert.Null(painting.DeleteSelected(surface));
        Assert.False(painting.CopySelected(surface));

        surface.Cells[(0, 1)] = Grass;
        ChoiceChange cut = Assert.IsType<ChoiceChange>(painting.CutSelected(surface));
        Assert.Equal("cut tiles", cut.Name);
        Assert.Equal([new BrushTile(0, 1, Grass)], painting.Brush.Tiles);
        Assert.Equal([(5, 5)], surface.Cells.Keys);

        Assert.True(painting.PasteBrush());
        Assert.Equal(TileTool.Paint, painting.Tool);
        Assert.False(painting.HasSelection);

        painting.Choose(TileTool.Select);
        painting.Begin((0, 0), surface);
        painting.End(surface);
        painting.Follow(surface.Map);
        Assert.True(painting.HasSelection);
        painting.Follow(surface.Map with { Entity = 8 });
        Assert.False(painting.HasSelection);
    }

    /// <summary>
    /// Ctrl+A picks every cell holding a tile, and nothing where none does. The flips mirror the picked
    /// cells' tiles within the rectangle round them, each tile flipped too, over what is there, and
    /// pick the cells where they are now; nothing where they hold no tile.
    /// </summary>
    [Fact]
    public void EveryTileIsPickedAndThePickedFlipped()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Select, TileBrush.Empty);
        Assert.False(painting.SelectAll(surface));
        surface.Cells[(0, 0)] = Grass;
        surface.Cells[(1, 0)] = Dirt;
        surface.Cells[(4, 3)] = Dirt;
        Assert.True(painting.SelectAll(surface));
        Assert.Equal([(0, 0), (1, 0), (4, 3)], painting.Selected.Order());

        // An L of four cells, two holding tiles: across, the grass goes to the far side, flipped.
        Assert.True(painting.ClearSelection());
        painting.Begin((0, 0), surface);
        painting.DragTo((2, 0), surface);
        painting.End(surface);
        painting.Begin((2, 1), surface, TileSelectMode.Add);
        painting.End(surface);
        string before = surface.Tiles(surface.Map);
        ChoiceChange across = Assert.IsType<ChoiceChange>(painting.FlipSelected(surface, up: false));
        Assert.Equal(("flip tiles", before, surface.Tiles(surface.Map)), (across.Name, across.Before, across.After));
        Assert.Equal(new Tile(Grass.Slice, FlipX: true), surface.Cells[(2, 0)]);
        Assert.Equal(new Tile(Dirt.Slice, FlipX: true), surface.Cells[(1, 0)]);
        Assert.False(surface.Cells.ContainsKey((0, 0)));
        Assert.Equal([(0, 0), (0, 1), (1, 0), (2, 0)], painting.Selected.Order());

        // Up, between the two rows the cells are on: what the bottom row holds goes to the top one.
        ChoiceChange up = Assert.IsType<ChoiceChange>(painting.FlipSelected(surface, up: true));
        Assert.Equal("flip tiles", up.Name);
        Assert.Equal(new Tile(Dirt.Slice, FlipX: true, FlipY: true), surface.Cells[(1, 1)]);
        Assert.Equal(new Tile(Grass.Slice, FlipX: true, FlipY: true), surface.Cells[(2, 1)]);
        Assert.Equal([(0, 0), (0, 1), (1, 1), (2, 1)], painting.Selected.Order());
        Assert.Equal(Dirt, surface.Cells[(4, 3)]);

        painting.Begin((7, 7), surface);
        painting.End(surface);
        Assert.Null(painting.FlipSelected(surface, up: false));
        Assert.Equal([(7, 7)], painting.Selected);
    }

    /// <summary>
    /// An undo of a move or a flip picks the cells again where they were before it, and a redo where
    /// they were after, while Select is chosen for that Tilemap; with another tool, another Tilemap,
    /// or a change Select did not make, the cells are left as they are.
    /// </summary>
    [Fact]
    public void TheUndoPicksTheCellsAgain()
    {
        (TilePainting painting, Surface surface) = Painting(TileTool.Select, TileBrush.Empty);
        surface.Cells[(0, 0)] = Grass;
        painting.Begin((0, 0), surface);
        painting.End(surface);
        painting.Begin((0, 0), surface);
        painting.DragTo((3, 2), surface);
        Change moved = Assert.IsType<ChoiceChange>(painting.End(surface));
        Assert.Equal([(3, 2)], painting.Selected);

        painting.Replayed(moved, forward: false);
        Assert.Equal([(0, 0)], painting.Selected);
        painting.Replayed(moved, forward: true);
        Assert.Equal([(3, 2)], painting.Selected);

        // A copy of it is not it, nor is a delete, which leaves the cells picked as they are.
        painting.Replayed(moved with { }, forward: false);
        Assert.Equal([(3, 2)], painting.Selected);
        Change deleted = painting.DeleteSelected(surface)!;
        painting.Replayed(deleted, forward: false);
        Assert.Equal([(3, 2)], painting.Selected);

        painting.Follow(surface.Map with { Entity = 8 });
        painting.Replayed(moved, forward: false);
        Assert.False(painting.HasSelection);
        painting.Follow(surface.Map);
        painting.Choose(TileTool.Paint);
        painting.Replayed(moved, forward: false);
        Assert.False(painting.HasSelection);
    }

    /// <summary>
    /// The tools are active only with one chosen and a Tilemap picked; with none picked a press
    /// paints nothing and no cell is under the pointer. A tool chosen raises Chosen, for the Tile
    /// Palette to be shown.
    /// </summary>
    [Fact]
    public void TheToolsPaintOnlyAPickedTilemap()
    {
        var painting = new TilePainting();
        int chosen = 0;
        painting.Chosen += () => chosen++;
        painting.Choose(TileTool.Paint);
        Assert.Equal(1, chosen);
        Assert.False(painting.Active);
        painting.Point((1, 1));
        Assert.Null(painting.Hover);
        Assert.False(painting.Begin((1, 1), new Surface()));

        var surface = new Surface();
        painting.Follow(surface.Map);
        Assert.True(painting.Active);
        painting.Choose(TileTool.None);
        Assert.False(painting.Active);
        Assert.Equal(1, chosen);

        // A point on the Tilemap's plane is in the cell it is in, half a unit a tile.
        Assert.Equal((2, -1), surface.Map.CellOf(new Vector2(1.2f, -0.1f)));
        Assert.Null(surface.Map.CellOf(null));
        Assert.Null((surface.Map with { TileSize = Vector2.Zero }).CellOf(Vector2.One));
        Assert.Equal(
            [new Vector3(0.5f, 0f, 0f), new Vector3(1.5f, 0f, 0f), new Vector3(1.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f)],
            surface.Map.Corners(new TileArea(1, 0, 2, 1)));
    }

    /// <summary>
    /// The Tile Palette picks a slice clicked, and the slices a drag covers as a block placed as they
    /// are in the image, its top row the block's highest; it chooses Paint where no tool is chosen,
    /// says what the brush is, and marks the slices in it.
    /// </summary>
    [Fact]
    public void ThePalettePicksASliceOrABlock()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-palette-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "sprites"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(root, "sprites", "tiles.png"));
        try
        {
            var database = AssetDatabase.Open(root);
            SpriteSlice Slice(ulong id, string name, int x, int y) => new(id, name, x, y, 16, 16, Vector2.Zero, Vector4.Zero);
            database.Set("sprites/tiles.png", database.SettingsOf("sprites/tiles.png") with { TextureType = ImportTextureType.Sprite });
            database.SetSprites("sprites/tiles.png", new SpriteSheet(SpriteMode.Multiple, 64, 64, [Slice(1, "a", 0, 0), Slice(2, "b", 16, 0), Slice(3, "c", 0, 16), Slice(4, "d", 16, 16), Slice(5, "e", 48, 16)]));
            Picks(database);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Picks(AssetDatabase database)
    {
        var painting = new TilePainting();
        var palette = new TilePaletteViewModel(() => database, painting);
        palette.Follow("sprites/tiles.png");
        Assert.True(palette.HasTiles);
        Assert.Equal((64u, 64u), (palette.Picture!.SourceWidth, palette.Picture.SourceHeight));
        Assert.Equal((new Vector2(0.25f, 0f), new Vector2(0.5f, 0.25f)), palette.PartOf(2));
        Assert.Null(palette.PartOf(9));
        int version = palette.Version;
        palette.Follow("sprites/tiles.png");
        Assert.Equal(version, palette.Version);

        palette.Pick(new Vector2(20f, 4f), new Vector2(20f, 4f));
        Assert.Equal(TileTool.Paint, painting.Tool);
        Assert.Equal(TileBrush.Of(new Tile(2)).Tiles, painting.Brush.Tiles);
        Assert.Equal("b", palette.Said);
        Assert.True(palette.IsPicked(2));
        Assert.False(palette.IsPicked(1));

        palette.Pick(new Vector2(2f, 2f), new Vector2(30f, 30f));
        Assert.Equal((2, 2), (painting.Brush.Width, painting.Brush.Height));
        Assert.Equal(
            [new BrushTile(0, 1, new Tile(1)), new BrushTile(1, 1, new Tile(2)), new BrushTile(0, 0, new Tile(3)), new BrushTile(1, 0, new Tile(4))],
            painting.Brush.Tiles);
        Assert.Equal("2 × 2 tiles", palette.Said);

        painting.Flip(up: false);
        Assert.Equal("2 × 2 tiles", palette.Said);
        palette.Pick(new Vector2(50f, 20f), new Vector2(50f, 20f));
        painting.Flip(up: false);
        Assert.Equal("e, flipped across", palette.Said);

        // Where nothing is, nothing is picked.
        palette.Pick(new Vector2(40f, 2f), new Vector2(40f, 2f));
        Assert.Equal("e, flipped across", palette.Said);

        // The brush's tiles met as a collision says, written into the sidecar; a block of slices met
        // in different ways is a dash, and the same again changes nothing.
        Assert.Equal(TileCollision.Solid, palette.Collision);
        Assert.True(palette.SetCollision(TileCollision.OneWay));
        Assert.Equal(TileCollision.OneWay, palette.Collision);
        Assert.False(palette.SetCollision(TileCollision.OneWay));
        Assert.Equal(TileCollision.OneWay, AssetDatabase.Open(database.Root).SpritesOf("sprites/tiles.png").Slice(5)!.Value.Collision);
        palette.Pick(new Vector2(30f, 20f), new Vector2(50f, 20f));
        Assert.Null(palette.Collision);
        Assert.True(palette.SetCollision(TileCollision.None));
        Assert.Equal(TileCollision.None, palette.Collision);
        Assert.Equal(TileCollision.None, AssetDatabase.Open(database.Root).SpritesOf("sprites/tiles.png").Slice(4)!.Value.Collision);

        // Their shape too: written, a dash where it differs, Drawn starting from what of the art
        // shows - all of this one - and Full again written as nothing, e left Traced.
        string? written = null;
        palette.Written += image => written = image;
        Assert.Equal(TileShapeKind.Full, palette.ShapeKind);
        Assert.True(palette.SetShape(TileShapeKind.Traced));
        Assert.Equal("sprites/tiles.png", written);
        Assert.Equal(TileShape.Traced(), AssetDatabase.Open(database.Root).SpritesOf("sprites/tiles.png").Slice(4)!.Value.Shape);
        palette.Pick(new Vector2(20f, 4f), new Vector2(20f, 4f));
        Assert.True(palette.SetShape(TileShapeKind.Drawn));
        SpriteSlice drawn = AssetDatabase.Open(database.Root).SpritesOf("sprites/tiles.png").Slice(2)!.Value;
        Assert.Equal(TileShape.Drawn([[new(0, 16), new(16, 16), new(16, 0), new(0, 0)]]), drawn.Shape);
        Assert.Equal(drawn.Shape.Shapes, palette.ShapeOf(drawn));
        palette.Pick(new Vector2(20f, 4f), new Vector2(30f, 20f));
        Assert.Null(palette.ShapeKind);
        Assert.True(palette.SetShape(TileShapeKind.Full));
        Assert.Equal(TileShapeKind.Full, palette.ShapeKind);
        SpriteSheet now = AssetDatabase.Open(database.Root).SpritesOf("sprites/tiles.png");
        Assert.Equal([TileShapeKind.Full, TileShapeKind.Full, TileShapeKind.Full, TileShapeKind.Full, TileShapeKind.Traced], now.Slices.Select(slice => slice.Shape.Kind));
        Assert.Single(File.ReadAllText(Path.Combine(database.Root, "sprites", "tiles.png.abyss")).Split("\"shape\"").Skip(1));

        painting.SetBrush(TileBrush.Empty);
        Assert.False(palette.CanSetCollision);
        Assert.Null(palette.ShapeSlice);
    }

    /// <summary>
    /// The 2D Object menu makes a Tilemap, whose section is its Tile Set, Tile Size, Color, Sorting
    /// Layer and Order in Layer; painted in a world, a stroke is one step of the undo and of the redo.
    /// </summary>
    [Fact]
    public void ATilemapIsMadePaintedAndUndone()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        ulong made = 0;
        editor.Maker = (into, document) => made = SceneFile.Apply(into, document).Entities[0];
        editor.Refresh();
        editor.Show();

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Tilemap, null));
        ulong map = made;
        editor.Hierarchy.Edits.EndRename(true);
        editor.Select(map);
        editor.Refresh();
        editor.Show();
        InspectorSection section = Assert.Single(editor.Inspector.Sections, each => each.Title == "Tilemap");
        Assert.NotNull(section.Rows);
        Assert.Equal(["Tile Set", "Tile Size", "Color", "Sorting Layer", "Order in Layer"], section.Rows.Select(row => row.Label));

        ComponentId tilemap = world.ComponentByName(TilemapEditor.Component)!.Value;
        world.SetChoice(map, tilemap, TilemapEditor.Tileset, """{"image":"textures/checker.png"}""");
        var surface = new WorldTileSurface(world);
        TileTarget target = surface.Target(map)!;
        Assert.Equal((Vector2.One, "textures/checker.png"), (target.TileSize, target.Tileset));

        TilePainting painting = editor.TilePainting;
        painting.Follow(target);
        painting.SetBrush(TileBrush.Of(Grass));
        painting.Choose(TileTool.Paint);
        painting.Begin((0, 0), surface);
        painting.DragTo((3, 0), surface);
        editor.Do(painting.End(surface)!);
        Assert.Equal(Grass, world.Tilemaps.TileAt(map, 2, 0));

        editor.History.Undo.Execute();
        Assert.True(world.Tilemaps.TileAt(map, 2, 0).IsNone);
        editor.History.Redo.Execute();
        Assert.Equal(Grass, world.Tilemaps.TileAt(map, 3, 0));

        // An entity with no Tilemap is none to paint; nor is one gone, as the one picked is for a frame once
        // another scene is opened or Stop takes away what was made while the game played.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprite, null));
        Assert.Null(surface.Target(made));
        editor.History.Undo.Execute();
        Assert.Null(surface.Target(made));

        // Escape puts a stroke back, and leaves nothing to undo.
        painting.Begin((0, 1), surface);
        painting.Cancel(surface);
        Assert.True(world.Tilemaps.TileAt(map, 0, 1).IsNone);
        Assert.Equal(Grass, world.Tilemaps.TileAt(map, 0, 0));
    }
}
