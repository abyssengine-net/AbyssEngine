using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// What a cell of a Tilemap holds: a slice of its tile set, by the slice's identity, flipped across
/// or up; <see cref="None"/> for nothing.
/// </summary>
/// <remarks>
/// A slice is found by its name with <see cref="WorldTilemaps.TileNamed"/>. Its identity stays with it
/// as the image is cut again and its slices renamed or put in another order, so a tile a game keeps
/// stays the slice it was.
/// </remarks>
/// <param name="Slice">The slice's identity, zero for none.</param>
/// <param name="FlipX">Whether it is flipped across, its left on the right.</param>
/// <param name="FlipY">Whether it is flipped up, its top at the bottom.</param>
public readonly record struct Tile(ulong Slice, bool FlipX = false, bool FlipY = false)
{
    /// <summary>Nothing: what an empty cell holds, and what empties one.</summary>
    public static Tile None => default;

    /// <summary>Whether it is nothing.</summary>
    public bool IsNone => Slice == 0;

    /// <summary>The same slice, flipped across as <paramref name="flipX"/> and up as <paramref name="flipY"/> say.</summary>
    public Tile Flipped(bool flipX, bool flipY) => this with { FlipX = flipX, FlipY = flipY };

    internal static Tile Of(in NativeTileCell cell) =>
        new(cell.Slice, (cell.Flags & NativeTileCell.FlipX) != 0, (cell.Flags & NativeTileCell.FlipY) != 0);

    internal NativeTileCell At(int x, int y) => new()
    {
        X = x,
        Y = y,
        Slice = Slice,
        Flags = (FlipX ? NativeTileCell.FlipX : 0) | (FlipY ? NativeTileCell.FlipY : 0),
    };
}

/// <summary>
/// One line of the outline Physics 2D meets a Tilemap's tiles by, in the Tilemap's own units: a loop
/// round a region of solid tiles, the solid on the left of each piece, or the top of a row of one-way
/// tiles. See <see cref="WorldTilemaps.Outlines"/>.
/// </summary>
/// <param name="Points">Its corners, in order; a loop's last joined to its first.</param>
/// <param name="Closed">Whether it is a loop.</param>
/// <param name="OneWay">Whether it is the top of one-way tiles, met from above alone.</param>
public sealed record TileOutline(IReadOnlyList<Vector2> Points, bool Closed, bool OneWay);

/// <summary>A tile and the cell it goes in: how many tiles along X and up Y from its Tilemap's origin.</summary>
/// <param name="X">How many tiles along X.</param>
/// <param name="Y">How many tiles up Y.</param>
/// <param name="Tile">What the cell holds.</param>
public readonly record struct PlacedTile(int X, int Y, Tile Tile);

/// <summary>
/// Tilemaps, as a game drives them from its code: an entity's <c>Tilemap</c> given its tiles by where
/// they are, one or many at once, read, cleared, and given its tile set.
/// </summary>
/// <remarks>
/// A cell is a whole number of tiles along X and up Y from its Tilemap's entity, the cell at 0, 0
/// filling the square from its origin to one tile along each; <see cref="CellAt"/> says which cell
/// a point of the world is over. Many tiles set at once — a level built from code — write the
/// Tilemap's tiles once, and each square of 16 by 16 cells changed is made again once, at the next
/// frame.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldTilemaps(World world)
{
    /// <summary>Puts <paramref name="tile"/> in the cell at <paramref name="x"/>, <paramref name="y"/> of the Tilemap on an entity; <see cref="Tile.None"/> empties it.</summary>
    /// <exception cref="AbyssException">
    /// The id packs no entity, the entity is gone, it carries no Tilemap, or its tiles cannot be read
    /// (<see cref="AbyssStatus.InvalidTiles"/>).
    /// </exception>
    public void SetTile(ulong entity, int x, int y, Tile tile)
    {
        NativeTileCell cell = tile.At(x, y);
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_set_tiles(world.Handle, entity, &cell, 1),
                nameof(AbyssFfi.abyss_tilemaps_set_tiles));
        }
    }

    /// <summary>Puts each of <paramref name="tiles"/> in its cell of the Tilemap on an entity, writing its tiles once.</summary>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public void SetTiles(ulong entity, ReadOnlySpan<PlacedTile> tiles)
    {
        NativeTileCell[] cells = new NativeTileCell[tiles.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            cells[i] = tiles[i].Tile.At(tiles[i].X, tiles[i].Y);
        }

        lock (world.TilemapsLock)
        {
            fixed (NativeTileCell* first = cells)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_tilemaps_set_tiles(world.Handle, entity, first, (uint)cells.Length),
                    nameof(AbyssFfi.abyss_tilemaps_set_tiles));
            }
        }
    }

    /// <summary>What the cell at <paramref name="x"/>, <paramref name="y"/> of the Tilemap on an entity holds: <see cref="Tile.None"/> for nothing.</summary>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public Tile TileAt(ulong entity, int x, int y)
    {
        NativeTileCell cell;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_tile(world.Handle, entity, x, y, &cell),
                nameof(AbyssFfi.abyss_tilemaps_tile));
        }

        return Tile.Of(cell);
    }

    /// <summary>Every cell of the Tilemap on an entity holding a tile, and its tile.</summary>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public IReadOnlyList<PlacedTile> Tiles(ulong entity)
    {
        lock (world.TilemapsLock)
        {
            uint count;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_tiles(world.Handle, entity, null, 0, &count),
                nameof(AbyssFfi.abyss_tilemaps_tiles));

            var cells = new NativeTileCell[count];
            fixed (NativeTileCell* first = cells)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_tilemaps_tiles(world.Handle, entity, first, count, &count),
                    nameof(AbyssFfi.abyss_tilemaps_tiles));
            }

            return [.. cells.Take((int)count).Select(cell => new PlacedTile(cell.X, cell.Y, Tile.Of(cell)))];
        }
    }

    /// <summary>
    /// Fills the cells of the Tilemap on an entity joined by their sides to the cell at
    /// <paramref name="x"/>, <paramref name="y"/>, holding what it holds, with <paramref name="tile"/>
    /// — <see cref="Tile.None"/> empties them — writing its tiles once: how many changed.
    /// </summary>
    /// <remarks>
    /// Empty cells are joined no further than the smallest rectangle round the Tilemap's tiles and the
    /// cell, so a fill outside its tiles does not go on for ever.
    /// </remarks>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public int Fill(ulong entity, int x, int y, Tile tile)
    {
        NativeTileCell cell = tile.At(x, y);
        uint count;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_fill(world.Handle, entity, &cell, &count),
                nameof(AbyssFfi.abyss_tilemaps_fill));
        }

        return (int)count;
    }

    /// <summary>Takes every tile off the Tilemap on an entity.</summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Tilemap.</exception>
    public void Clear(ulong entity)
    {
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_clear(world.Handle, entity),
                nameof(AbyssFfi.abyss_tilemaps_clear));
        }
    }

    /// <summary>
    /// How wide and tall a tile of the Tilemap on an entity is, in units: its Tile Size each way that
    /// says one, and its tile set's own where it says zero — a tile's pixels over its Pixels Per Unit,
    /// as a sprite of the slice would be drawn — or a unit while its tile set's slices are not known.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Tilemap.</exception>
    public Vector2 TileSize(ulong entity)
    {
        Vector2 size;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_tile_size(world.Handle, entity, (float*)&size),
                nameof(AbyssFfi.abyss_tilemaps_tile_size));
        }

        return size;
    }

    /// <summary>The cell of the Tilemap on an entity that the world's point <paramref name="point"/> is over: what a character stands on, or what was clicked.</summary>
    /// <exception cref="AbyssException">
    /// The id packs no entity, the entity is gone, it carries no Tilemap, or its tiles are no size
    /// across (<see cref="AbyssStatus.InvalidTiles"/>).
    /// </exception>
    public (int X, int Y) CellAt(ulong entity, Vector3 point)
    {
        int x;
        int y;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_cell_at(world.Handle, entity, point.X, point.Y, point.Z, &x, &y),
                nameof(AbyssFfi.abyss_tilemaps_cell_at));
        }

        return (x, y);
    }

    /// <summary>
    /// The version of the outline of the Tilemap on an entity as Physics 2D meets it, which changes only
    /// as the outline does: as its tiles, its tile set's collisions or its tile size change.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public ulong OutlineVersion(ulong entity)
    {
        ulong version;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_outline_version(world.Handle, entity, &version),
                nameof(AbyssFfi.abyss_tilemaps_outline_version));
        }

        return version;
    }

    /// <summary>
    /// The outline of the Tilemap on an entity as Physics 2D meets it, and its version: a loop round
    /// each region of solid tiles joined by their sides, each straight run one piece, and a line along
    /// the top of each row of one-way tiles, in the Tilemap's own units. A tile's slice says how it is
    /// met (<see cref="SpriteSlice.Collision"/>); while the world knows none of the tile set's slices,
    /// every tile is solid.
    /// </summary>
    /// <exception cref="AbyssException">As <see cref="SetTile"/> says.</exception>
    public IReadOnlyList<TileOutline> Outlines(ulong entity, out ulong version)
    {
        lock (world.TilemapsLock)
        {
            ulong made;
            uint points;
            uint paths;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_outlines(world.Handle, entity, &made, null, 0, &points, null, 0, &paths),
                nameof(AbyssFfi.abyss_tilemaps_outlines));

            var corners = new Vector2[points];
            var lines = new NativeTileOutlinePath[paths];
            fixed (Vector2* firstCorner = corners)
            fixed (NativeTileOutlinePath* firstLine = lines)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_tilemaps_outlines(world.Handle, entity, &made, firstCorner, points, &points, firstLine, paths, &paths),
                    nameof(AbyssFfi.abyss_tilemaps_outlines));
            }

            version = made;
            return [.. lines.Select(line => new TileOutline(
                corners.AsSpan((int)line.First, (int)line.Count).ToArray(),
                (line.Flags & NativeTileOutlinePath.Closed) != 0,
                (line.Flags & NativeTileOutlinePath.OneWay) != 0))];
        }
    }

    /// <summary>The slice called <paramref name="name"/> of the tile set of the Tilemap on an entity, as a tile, as it is.</summary>
    /// <exception cref="AbyssException">
    /// The Tilemap has no tile set from a file, the world has not been given its slices, or it has no
    /// slice of that name, which says the names it has (<see cref="AbyssStatus.InvalidSpriteSheet"/>);
    /// or the id packs no entity, the entity is gone, or it carries no Tilemap.
    /// </exception>
    public Tile TileNamed(ulong entity, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ulong slice;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_slice_named(world.Handle, entity, name, &slice),
                nameof(AbyssFfi.abyss_tilemaps_slice_named));
        }

        return new Tile(slice);
    }

    /// <summary>Gives the Tilemap on an entity <paramref name="image"/> as its tile set, <c>default</c> for none.</summary>
    /// <remarks>A scene keeps it as one of the Tilemap's choices, <c>tileset</c>, as a sprite keeps its image.</remarks>
    /// <exception cref="AbyssException">The image is not one, the id packs no entity, the entity is gone, or it carries no Tilemap.</exception>
    public void SetTileset(ulong entity, ImageId image)
    {
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_set_tileset(world.Handle, entity, image.Value),
                nameof(AbyssFfi.abyss_tilemaps_set_tileset));
        }
    }

    /// <summary>The image the Tilemap on an entity takes its tiles from: <c>default</c> for none, and for one the engine neither made nor read.</summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Tilemap.</exception>
    public ImageId Tileset(ulong entity)
    {
        ulong image;
        lock (world.TilemapsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_tilemaps_tileset(world.Handle, entity, &image),
                nameof(AbyssFfi.abyss_tilemaps_tileset));
        }

        return new ImageId(image);
    }
}

public sealed unsafe partial class World
{
    /// <summary>What calls about Tilemaps take turns on, as a game's systems running together ask.</summary>
    internal readonly object TilemapsLock = new();

    /// <summary>Tilemaps, as a game drives them from its code; see <see cref="WorldTilemaps"/>.</summary>
    public WorldTilemaps Tilemaps => new(this);
}
