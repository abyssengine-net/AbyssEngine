using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Tile Palette: the picked Tilemap's tile set, its slices drawn on its picture, a click picking
/// one as the brush and a drag a block of them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its tiles are the image's slices</b>, as the Sprite Editor cut it; an image not cut into any
/// has none to pick, and its Sprite Editor is a button away. Read again as the image or its slices
/// change.
/// </para>
/// <para>
/// <b>How a tile is met</b> by Physics 2D's Tilemap Collider 2D - Solid, None or One-Way - and
/// <b>what of its cell it fills</b> - Full, Traced or Drawn - are its slice's, set here for the
/// brush's slices and written into the image's sidecar at once, the world told as the Sprite
/// Editor's Apply tells it. A slice made Drawn starts from what of its art shows; its points are
/// dragged in the Sprite Editor.
/// </para>
/// <para>
/// <b>A block</b> is the slices a drag covers, placed as they are in the image: a slice's place in
/// the block is how many of the smallest of them it is from the block's left, and down from its top,
/// so a tree cut in two by four is painted as a tree.
/// </para>
/// </remarks>
public sealed class TilePaletteViewModel
{
    /// <summary>The most pixels a side of the picture is read at; a larger image is read smaller.</summary>
    public const uint PictureSize = 2048;

    private readonly Func<AssetDatabase> _database;
    private readonly TilePainting _painting;
    private readonly TextureImports? _textures;
    private readonly Dictionary<(ulong Id, int X, int Y, int Width, int Height, float Smoothing), IReadOnlyList<IReadOnlyList<Vector2>>> _traced = [];
    private DateTime _written;

    /// <summary>
    /// A palette for <paramref name="painting"/>'s brush, reading its images from what
    /// <paramref name="database"/> gives, and telling the world an image's slices through
    /// <paramref name="textures"/> as their collisions change.
    /// </summary>
    public TilePaletteViewModel(Func<AssetDatabase> database, TilePainting painting, TextureImports? textures = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(painting);
        _database = database;
        _painting = painting;
        _textures = textures;
    }

    /// <summary>Raised when the slices of an image, by its path, have been written from the palette.</summary>
    public event Action<string>? Written;

    /// <summary>What went wrong writing a collision, or empty.</summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>
    /// How the brush's tiles are met, where every one of them is met alike; null for none, or for
    /// tiles met in different ways.
    /// </summary>
    public TileCollision? Collision
    {
        get
        {
            TileCollision[] kinds = [.. _painting.Brush.Tiles
                .Select(each => Sheet.Slice(each.Tile.Slice))
                .OfType<SpriteSlice>()
                .Select(slice => slice.Collision)
                .Distinct()];
            return kinds.Length == 1 ? kinds[0] : null;
        }
    }

    /// <summary>Whether the brush holds tiles of the tile set, whose collision can be set.</summary>
    public bool CanSetCollision => _painting.Brush.Tiles.Any(each => Sheet.Slice(each.Tile.Slice) is not null);

    /// <summary>
    /// Has every tile of the brush's slices met as <paramref name="collision"/> says, written into the
    /// image's sidecar and told to the world; false where nothing changed or it could not be
    /// written, which <see cref="Note"/> says.
    /// </summary>
    public bool SetCollision(TileCollision collision) =>
        Rewrite(slice => slice with { Collision = collision });

    /// <summary>
    /// What of its cell each of the brush's tiles fills, where every one of them fills it alike; null
    /// for none, or for tiles of different kinds of shape.
    /// </summary>
    public TileShapeKind? ShapeKind
    {
        get
        {
            TileShapeKind[] kinds = [.. _painting.Brush.Tiles
                .Select(each => Sheet.Slice(each.Tile.Slice))
                .OfType<SpriteSlice>()
                .Select(slice => slice.Shape.Kind)
                .Distinct()];
            return kinds.Length == 1 ? kinds[0] : null;
        }
    }

    /// <summary>
    /// Has every tile of the brush's slices fill <paramref name="kind"/> of its cell - Traced keeping
    /// a smoothing it had, Drawn keeping its shapes or starting from what of its art shows - written
    /// into the image's sidecar and told to the world; false where nothing changed or it could not be
    /// written, which <see cref="Note"/> says.
    /// </summary>
    public bool SetShape(TileShapeKind kind) =>
        Rewrite(slice => slice with
        {
            Shape = (kind, slice.Shape.Kind) switch
            {
                (TileShapeKind.Full, _) => TileShape.Full,
                (TileShapeKind.Traced, TileShapeKind.Traced) or (TileShapeKind.Drawn, TileShapeKind.Drawn) => slice.Shape,
                (TileShapeKind.Traced, _) => TileShape.Traced(),
                _ => TileShapes.DrawnFrom(Traced(slice, TileShape.DefaultSmoothing), slice),
            },
        });

    /// <summary>The slice whose shape Edit Shape opens in the Sprite Editor: the brush's first of the tile set, or null.</summary>
    public SpriteSlice? ShapeSlice => _painting.Brush.Tiles
        .Select(each => Sheet.Slice(each.Tile.Slice))
        .OfType<SpriteSlice>()
        .Cast<SpriteSlice?>()
        .FirstOrDefault();

    /// <summary>
    /// The loops round what a tile of <paramref name="slice"/> fills of its cell, as Physics 2D meets
    /// it, each its corners in the slice's pixels from its top left corner down; a trace kept until
    /// the picture or the slice changes.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> ShapeOf(SpriteSlice slice) =>
        TileShapes.Loops(slice, smoothing => Traced(slice, smoothing));

    /// <summary>What of <paramref name="slice"/> shows in the picture, traced once a picture.</summary>
    private IReadOnlyList<IReadOnlyList<Vector2>> Traced(SpriteSlice slice, float smoothing)
    {
        var key = (slice.Id, slice.X, slice.Y, slice.Width, slice.Height, smoothing);
        if (!_traced.TryGetValue(key, out IReadOnlyList<IReadOnlyList<Vector2>>? loops))
        {
            loops = TileShapes.Traced(Picture, slice, smoothing);
            _traced[key] = loops;
        }

        return loops;
    }

    /// <summary>
    /// Has each of the brush's slices what <paramref name="change"/> makes of it, written into the
    /// image's sidecar and told to the world; false where nothing changed or it could not be
    /// written, which <see cref="Note"/> says.
    /// </summary>
    private bool Rewrite(Func<SpriteSlice, SpriteSlice> change)
    {
        HashSet<ulong> picked = [.. _painting.Brush.Tiles.Select(each => each.Tile.Slice)];
        if (Tileset.Length == 0 || !Sheet.Slices.Any(slice => picked.Contains(slice.Id) && change(slice) != slice))
        {
            return false;
        }

        AssetDatabase database = _database();
        SpriteSheet sheet = database.SpritesOf(Tileset);
        SpriteSheet changed = sheet with
        {
            Slices = [.. sheet.Slices.Select(slice => picked.Contains(slice.Id) ? change(slice) : slice)],
        };
        if (!database.SetSprites(Tileset, changed))
        {
            Note = database.Notes.Count > 0 ? database.Notes[^1] : $"{Tileset} could not be written";
            return false;
        }

        Note = string.Empty;
        Sheet = changed;
        _textures?.TellSheet(Tileset);
        Written?.Invoke(Tileset);
        return true;
    }

    /// <summary>The tile set shown, by its path under the asset root; empty for none.</summary>
    public string Tileset { get; private set; } = string.Empty;

    /// <summary>The tile set's slices, as its sidecar says them.</summary>
    public SpriteSheet Sheet { get; private set; } = SpriteSheet.None;

    /// <summary>The tile set's pixels, as read to draw; none for none, or one that cannot be read.</summary>
    public SourcePicture? Picture { get; private set; }

    /// <summary>Counts each new <see cref="Picture"/>: the panel sends it to its texture as this changes.</summary>
    public int Version { get; private set; }

    /// <summary>Whether the tile set is cut into slices: tiles to pick.</summary>
    public bool HasTiles => Sheet.Slices.Count > 0;

    /// <summary>What the brush is, as its row says: a tile's slice's name, flipped as it is, or how big a block is.</summary>
    public string Said
    {
        get
        {
            TileBrush brush = _painting.Brush;
            if (brush.IsEmpty)
            {
                return "None";
            }

            if (brush.Tiles.Count == 1 && brush.Tiles[0].Tile is var tile)
            {
                string name = Sheet.Slices.FirstOrDefault(slice => slice.Id == tile.Slice).Name ?? tile.Slice.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
                string flips = (tile.FlipX, tile.FlipY) switch
                {
                    (true, true) => ", flipped both ways",
                    (true, false) => ", flipped across",
                    (false, true) => ", flipped up",
                    _ => string.Empty,
                };
                return name + flips;
            }

            return $"{brush.Width} × {brush.Height} tiles";
        }
    }

    /// <summary>
    /// Shows <paramref name="tileset"/>, an image's path or empty for none: its slices read each time,
    /// and its picture again where the file changed.
    /// </summary>
    public void Follow(string tileset)
    {
        ArgumentNullException.ThrowIfNull(tileset);
        AssetDatabase database = _database();
        Sheet = tileset.Length == 0 ? SpriteSheet.None : database.SpritesOf(tileset);

        DateTime written = default;
        string? file = tileset.Length == 0 ? null : database.FileOf(tileset) ?? Path.Combine(database.Root, tileset);
        if (file is not null)
        {
            try
            {
                written = File.GetLastWriteTimeUtc(file);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
            {
                file = null;
            }
        }

        if (string.Equals(tileset, Tileset, StringComparison.Ordinal) && written == _written)
        {
            return;
        }

        Tileset = tileset;
        _written = written;
        _traced.Clear();
        try
        {
            Picture = file is null ? null : TextureImporter.Source(file, PictureSize);
        }
        catch (Native.AbyssException)
        {
            Picture = null;
        }

        Version++;
    }

    /// <summary>Where a slice is in the tile set's picture, as fractions of it from its top left; none for one it has not.</summary>
    public (Vector2 Min, Vector2 Max)? PartOf(ulong slice)
    {
        if (Picture is not { SourceWidth: > 0, SourceHeight: > 0 } picture
            || !Sheet.Slices.Any(each => each.Id == slice))
        {
            return null;
        }

        SpriteSlice found = Sheet.Slices.First(each => each.Id == slice);
        var size = new Vector2(picture.SourceWidth, picture.SourceHeight);
        return (new Vector2(found.X, found.Y) / size, new Vector2(found.X + found.Width, found.Y + found.Height) / size);
    }

    /// <summary>Whether <paramref name="slice"/> is in the brush.</summary>
    public bool IsPicked(ulong slice) => _painting.Brush.Tiles.Any(each => each.Tile.Slice == slice);

    /// <summary>
    /// The slices the rectangle from <paramref name="from"/> to <paramref name="to"/>, in the source's
    /// pixels from its top left, touches, as a block; one point is the slice under it.
    /// </summary>
    public TileBrush BlockOf(Vector2 from, Vector2 to)
    {
        Vector2 low = Vector2.Min(from, to);
        Vector2 high = Vector2.Max(from, to);
        SpriteSlice[] covered = [.. Sheet.Slices.Where(slice =>
            slice.Width > 0 && slice.Height > 0
            && slice.X <= high.X && slice.X + slice.Width >= low.X && slice.Y <= high.Y && slice.Y + slice.Height >= low.Y
            && (low != high || (low.X < slice.X + slice.Width && low.Y < slice.Y + slice.Height)))];
        if (covered.Length == 0)
        {
            return TileBrush.Empty;
        }

        if (low == high)
        {
            covered = [covered[0]];
        }

        int left = covered.Min(slice => slice.X);
        int top = covered.Min(slice => slice.Y);
        int width = covered.Min(slice => slice.Width);
        int height = covered.Min(slice => slice.Height);
        (int Column, int Row, ulong Id)[] placed = [.. covered.Select(slice => (
            (int)MathF.Round((slice.X - left) / (float)width),
            (int)MathF.Round((slice.Y - top) / (float)height),
            slice.Id))];
        int rows = placed.Max(each => each.Row) + 1;
        int columns = placed.Max(each => each.Column) + 1;

        // A cell two slices fall in holds the first; the image's rows run down, the Tilemap's up.
        var tiles = placed
            .GroupBy(each => (each.Column, each.Row))
            .Select(group => new BrushTile(group.Key.Column, rows - 1 - group.Key.Row, new Tile(group.First().Id)))
            .ToList();
        return new TileBrush(columns, rows, tiles);
    }

    /// <summary>
    /// Picks what the rectangle from <paramref name="from"/> to <paramref name="to"/> touches as the
    /// brush, and Paint where no tool is chosen: a click or a drag over the picture.
    /// </summary>
    public void Pick(Vector2 from, Vector2 to)
    {
        if (BlockOf(from, to) is not { IsEmpty: false } block)
        {
            return;
        }

        _painting.SetBrush(block);
        if (_painting.Tool is TileTool.None or TileTool.Erase or TileTool.Pick)
        {
            _painting.Choose(TileTool.Paint);
        }
    }
}
