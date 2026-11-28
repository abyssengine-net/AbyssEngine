using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>How the Sprite Editor's Slice cuts an image.</summary>
public enum SliceKind
{
    /// <summary>Cells of a size, from an offset, a padding apart.</summary>
    GridByCellSize,

    /// <summary>So many columns and rows, from an offset, a padding apart.</summary>
    GridByCellCount,

    /// <summary>A rectangle round each island of pixels that are not clear.</summary>
    Automatic,
}

/// <summary>What the Sprite Editor's canvas edits: the slices themselves, or the picked slice's shape.</summary>
public enum SpriteEditorMode
{
    /// <summary>The slices: drawn, moved and resized, their pivots dragged.</summary>
    Slices,

    /// <summary>What of its cell a tile of the picked slice fills, its drawn shapes' corners dragged.</summary>
    Shape,
}

/// <summary>
/// The Sprite Editor: an image of the Sprite type cut into slices - by a grid, automatically, or by
/// hand - each named, placed, given a pivot and a border, and written into its sidecar by Apply.
/// </summary>
/// <remarks>
/// <para>
/// <b>Slice cuts the image again</b>: what it makes replaces what was there, but a new slice over
/// an old one - covering most of it, or most of the new one - keeps the old one's identity, pivot
/// and border, so the sprites drawing it stay on it. Each is named after the image and its place
/// in the cut, from the top left, <c>coins_0</c>, <c>coins_1</c>; one over a slice whose name was
/// typed keeps that name. A slice drawn by hand is named after the image and a number no other
/// slice has.
/// </para>
/// <para>
/// <b>Kept in the source image's pixels</b>, from its top left corner, whole numbers, inside it.
/// A slice drawn by hand smaller than a pixel each way is not made.
/// </para>
/// <para>
/// <b>A slice's shape</b> - what of its cell a tile of it fills, as Physics 2D meets it and its
/// light casts from it - is Full, Traced or Drawn (<see cref="TileShape"/>), edited in the Shape
/// mode: a Drawn shape's corners dragged, snapped to the image's pixels and kept inside the slice,
/// a double-click on a line adding one and on a corner taking it out; Trace and Box start it from
/// what of the art shows.
/// </para>
/// <para>
/// <b>Nothing is written until Apply</b>, as the import settings' are; Revert puts back what the
/// sidecar says, and the editor's own undo takes back each edit until then - a drag one step.
/// </para>
/// </remarks>
public sealed class SpriteEditorViewModel : ObservableObject
{
    /// <summary>How large a picture of the image is drawn from, each way: an image larger is drawn smaller.</summary>
    public const uint Largest = 4096;

    /// <summary>The least an island is, each way, for Automatic to keep it.</summary>
    public const int LeastIsland = 4;

    /// <summary>How many edits the editor's own undo keeps.</summary>
    private const int Depth = 100;

    private readonly Func<AssetDatabase> _database;
    private readonly TextureImports? _textures;
    private readonly List<SpriteSlice> _slices = [];
    private readonly List<List<SpriteSlice>> _undone = [];
    private readonly List<List<SpriteSlice>> _redone = [];
    private readonly Dictionary<(int X, int Y, int Width, int Height, float Smoothing), IReadOnlyList<IReadOnlyList<Vector2>>> _traced = [];
    private SpriteSheet _saved = SpriteSheet.None;
    private SpriteEditorMode _mode;
    private ulong _picked;
    private bool _held;
    private string _note = string.Empty;

    /// <param name="database">The project's files, whose sidecars hold the slices.</param>
    /// <param name="textures">The project's texture imports, told of the slices as they are applied; null for none.</param>
    public SpriteEditorViewModel(Func<AssetDatabase> database, TextureImports? textures = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        _textures = textures;
        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
    }

    /// <summary>The image being cut, by its path under the asset root; null with none open.</summary>
    public string? Path { get; private set; }

    /// <summary>The image as it is, to draw; null before one is open, or where it could not be read.</summary>
    public SourcePicture? Picture { get; private set; }

    /// <summary>A number that changes whenever <see cref="Picture"/> does, for a panel to upload it again.</summary>
    public int PictureVersion { get; private set; }

    /// <summary>How wide the image is, in its own pixels.</summary>
    public int Width { get; private set; }

    /// <summary>How tall.</summary>
    public int Height { get; private set; }

    /// <summary>The slices, in the order sprites find them in.</summary>
    public IReadOnlyList<SpriteSlice> Slices => _slices;

    /// <summary>
    /// The slice picked; null for none. Kept by its identity, so one taken back and done again is
    /// picked again.
    /// </summary>
    public SpriteSlice? Picked => Find(_picked);

    /// <summary>What happened, or why nothing did: one line.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>Whether the slices differ from what the sidecar says.</summary>
    public bool Changed => Path is not null && !_slices.SequenceEqual(_saved.Slices);

    /// <summary>Writes the slices into the image's sidecar, and the world draws them.</summary>
    public RelayCommand Apply { get; }

    /// <summary>Raised when the slices of an image, by its path, have been written.</summary>
    public event Action<string>? Applied;

    /// <summary>Puts the slices back to what the sidecar says.</summary>
    public RelayCommand Revert { get; }

    /// <summary>Whether an edit can be taken back.</summary>
    public bool CanUndo => _undone.Count > 0;

    /// <summary>Whether one taken back can be done again.</summary>
    public bool CanRedo => _redone.Count > 0;

    /// <summary>How Slice cuts the image.</summary>
    public SliceKind Kind { get; set; } = SliceKind.GridByCellSize;

    /// <summary>Grid by Cell Size: how large a cell is, in pixels.</summary>
    public Vector2 CellSize { get; set; } = new(64, 64);

    /// <summary>Grid by Cell Count: how many columns and rows.</summary>
    public Vector2 CellCount { get; set; } = new(1, 1);

    /// <summary>A grid: how far in from the image's top left corner it starts, in pixels.</summary>
    public Vector2 Offset { get; set; }

    /// <summary>A grid: how far apart its cells are, in pixels.</summary>
    public Vector2 Padding { get; set; }

    /// <summary>A grid: whether a cell with nothing in it is kept.</summary>
    public bool KeepEmpty { get; set; }

    /// <summary>The pivot Slice gives the slices it makes, as a sprite's Pivot says one.</summary>
    public Vector2 NewPivot { get; set; }

    /// <summary>What the canvas edits: the slices, or the picked slice's shape.</summary>
    public SpriteEditorMode Mode
    {
        get => _mode;
        set => Set(ref _mode, value);
    }

    /// <summary>The kinds Slice offers, in its list's order.</summary>
    public static IReadOnlyList<SliceKind> Kinds { get; } = Enum.GetValues<SliceKind>();

    /// <summary>
    /// Opens the image at <paramref name="path"/>: its picture read from its source, its slices
    /// from its sidecar. What was being cut and not applied is left as it was.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    /// <returns>False, opening nothing, where the image cannot be read; <see cref="Note"/> says why.</returns>
    public bool Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AssetDatabase database = _database();
        string source = System.IO.Path.Combine(database.Root, path.Replace('/', System.IO.Path.DirectorySeparatorChar));

        SourcePicture picture;
        try
        {
            picture = TextureImporter.Source(source, Largest);
        }
        catch (AbyssException refused)
        {
            Note = $"{path} could not be read: {refused.Message}";
            return false;
        }

        Path = path;
        Picture = picture;
        PictureVersion++;
        _traced.Clear();
        (Width, Height) = ((int)picture.SourceWidth, (int)picture.SourceHeight);
        _saved = database.SpritesOf(path);
        _slices.Clear();
        _slices.AddRange(_saved.Slices);
        _undone.Clear();
        _redone.Clear();
        _picked = 0;
        Note = _saved.Mode == SpriteMode.Multiple || database.SettingsOf(path).TextureType == ImportTextureType.Sprite
            ? string.Empty
            : "its Texture Type is not Sprite, so its slices are not drawn";
        Notify(string.Empty);
        return true;
    }

    /// <summary>
    /// Reads the open image's slices from its sidecar again, as something else wrote them, keeping
    /// the picked slice and the picture; what was done before can no longer be taken back.
    /// </summary>
    public void Reread()
    {
        if (Path is null)
        {
            return;
        }

        _saved = _database().SpritesOf(Path);
        _slices.Clear();
        _slices.AddRange(_saved.Slices);
        _undone.Clear();
        _redone.Clear();
        if (Find(_picked) is null)
        {
            _picked = 0;
        }

        Notify(string.Empty);
    }

    /// <summary>Closes the image, leaving what was not applied unwritten.</summary>
    public void Close()
    {
        Path = null;
        Picture = null;
        PictureVersion++;
        _slices.Clear();
        _undone.Clear();
        _redone.Clear();
        _picked = 0;
        _saved = SpriteSheet.None;
        Note = string.Empty;
        Notify(string.Empty);
    }

    /// <summary>Picks the slice of identity <paramref name="id"/>, or none with zero or one that is not there.</summary>
    public void Pick(ulong id)
    {
        if (Set(ref _picked, Find(id) is null ? 0 : id, nameof(Picked)))
        {
            Notify(nameof(Picked));
        }
    }

    /// <summary>The topmost slice at a point of the image - the last listed - or null.</summary>
    public SpriteSlice? At(int x, int y)
    {
        for (int at = _slices.Count - 1; at >= 0; at--)
        {
            if (_slices[at].Holds(x, y))
            {
                return _slices[at];
            }
        }

        return null;
    }

    /// <summary>
    /// Cuts the image again, as <see cref="Kind"/> and the grid's settings say; see the class's
    /// notes for what is kept. One edit.
    /// </summary>
    /// <returns>How many slices it made.</returns>
    public int Slice()
    {
        if (Path is null)
        {
            return 0;
        }

        List<(int X, int Y, int Width, int Height)> cut;
        try
        {
            cut = Kind switch
            {
                SliceKind.Automatic => [.. SpriteSheet.Islands(SourceOf(Path), LeastIsland).Islands],
                SliceKind.GridByCellCount => Grid(CountedCell()),
                _ => Grid(((int)CellSize.X, (int)CellSize.Y)),
            };
        }
        catch (AbyssException refused)
        {
            Note = $"{Path} could not be read: {refused.Message}";
            return 0;
        }

        Step();
        List<SpriteSlice> was = [.. _slices];
        _slices.Clear();
        var taken = new HashSet<ulong>();
        string stem = Stem;
        int place = 0;
        foreach ((int x, int y, int width, int height) in cut)
        {
            string named = $"{stem}_{place++}";
            SpriteSlice? over = Covered(was, x, y, width, height, taken);
            if (over is { } kept)
            {
                taken.Add(kept.Id);
                _slices.Add(kept with { Name = Numbered(kept.Name, stem) ? named : kept.Name, X = x, Y = y, Width = width, Height = height });
            }
            else
            {
                _slices.Add(new SpriteSlice(SpriteSlice.NewId(), named, x, y, width, height, NewPivot, Vector4.Zero));
            }
        }

        Note = cut.Count == 1 ? "cut into 1 slice" : $"cut into {cut.Count} slices";
        Edited();
        return cut.Count;
    }

    /// <summary>
    /// Makes a slice of the rectangle drawn from (<paramref name="x"/>, <paramref name="y"/>),
    /// <paramref name="width"/> by <paramref name="height"/>, kept inside the image, and picks it: one
    /// edit. Null, making none, for one less than a pixel each way.
    /// </summary>
    public SpriteSlice? Add(int x, int y, int width, int height)
    {
        if (Path is null || Fit(x, y, width, height) is not { } fitted)
        {
            return null;
        }

        Step();
        var made = new SpriteSlice(SpriteSlice.NewId(), NextName(_slices), fitted.X, fitted.Y, fitted.Width, fitted.Height, NewPivot, Vector4.Zero);
        _slices.Add(made);
        _picked = made.Id;
        Edited();
        return made;
    }

    /// <summary>Takes the picked slice away: one edit.</summary>
    public void Remove()
    {
        if (Picked is not { } picked)
        {
            return;
        }

        Step();
        _slices.RemoveAll(slice => slice.Id == picked.Id);
        _picked = 0;
        Edited();
    }

    /// <summary>
    /// Gives the slice of <paramref name="changed"/>'s identity what it says - its name, its
    /// rectangle kept inside the image and at least a pixel each way, its pivot, its border kept
    /// within it - as one edit, or as part of the edit being held (<see cref="Hold"/>). A name
    /// another slice has is refused, and <see cref="Note"/> says so.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool Change(SpriteSlice changed)
    {
        int at = _slices.FindIndex(slice => slice.Id == changed.Id);
        if (at < 0 || Fit(changed.X, changed.Y, changed.Width, changed.Height) is not { } fitted)
        {
            return false;
        }

        string name = changed.Name.Trim();
        if (name.Length == 0 || _slices.Any(slice => slice.Id != changed.Id && slice.Name == name))
        {
            Note = name.Length == 0 ? "a slice needs a name" : $"another slice is called {name}";
            name = _slices[at].Name;
        }

        TileShape shape = changed.Shape.Kind == TileShapeKind.Drawn
            ? TileShape.Drawn(changed.Shape.Shapes.Select(corners => corners.Select(corner => Vector2.Clamp(corner, Vector2.Zero, new Vector2(fitted.Width, fitted.Height)))))
            : changed.Shape;
        Vector4 border = Vector4.Clamp(changed.Border, Vector4.Zero, new Vector4(fitted.Width, fitted.Height, fitted.Width, fitted.Height));
        border.Z = MathF.Min(border.Z, fitted.Width - border.X);
        border.W = MathF.Min(border.W, fitted.Height - border.Y);
        SpriteSlice now = changed with
        {
            Name = name,
            X = fitted.X,
            Y = fitted.Y,
            Width = fitted.Width,
            Height = fitted.Height,
            Pivot = float.IsFinite(changed.Pivot.X) && float.IsFinite(changed.Pivot.Y) ? changed.Pivot : _slices[at].Pivot,
            Border = border,
            Shape = shape,
        };

        if (now == _slices[at])
        {
            return false;
        }

        if (!_held)
        {
            Step();
        }

        _slices[at] = now;
        Edited();
        return true;
    }

    /// <summary>
    /// The loops round what a tile of <paramref name="slice"/> fills of its cell, as Physics 2D meets
    /// it, each its corners in the slice's pixels from its top left corner down; a trace kept until
    /// the picture changes.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> ShapeOf(SpriteSlice slice) =>
        TileShapes.Loops(slice, smoothing => Traced(slice, smoothing));

    /// <summary>
    /// Has a tile of the picked slice fill <paramref name="kind"/> of its cell - Traced keeping a
    /// smoothing it had, Drawn keeping its shapes or starting from what of its art shows: one edit.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool SetShape(TileShapeKind kind)
    {
        if (Picked is not { } picked)
        {
            return false;
        }

        TileShape shape = (kind, picked.Shape.Kind) switch
        {
            (TileShapeKind.Full, _) => TileShape.Full,
            (TileShapeKind.Traced, TileShapeKind.Traced) or (TileShapeKind.Drawn, TileShapeKind.Drawn) => picked.Shape,
            (TileShapeKind.Traced, _) => TileShape.Traced(),
            _ => TileShapes.DrawnFrom(Traced(picked, TileShape.DefaultSmoothing), picked),
        };
        return Change(picked with { Shape = shape });
    }

    /// <summary>Straightens the picked slice's Traced shape by <paramref name="smoothing"/> pixels, at or above zero: one edit, or part of the one held.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool SetSmoothing(float smoothing) =>
        Picked is { Shape.Kind: TileShapeKind.Traced } picked && float.IsFinite(smoothing)
        && Change(picked with { Shape = TileShape.Traced(MathF.Max(0f, smoothing)) });

    /// <summary>
    /// Makes the picked slice's shape Drawn, round what of its art shows - its holes left out - as
    /// a Traced shape of it would be: one edit.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool TraceShape()
    {
        if (Picked is not { } picked)
        {
            return false;
        }

        float smoothing = picked.Shape.Kind == TileShapeKind.Traced ? picked.Shape.Smoothing : TileShape.DefaultSmoothing;
        return Change(picked with { Shape = TileShapes.DrawnFrom(Traced(picked, smoothing), picked) });
    }

    /// <summary>Makes the picked slice's shape Drawn, a box round what of its art shows: one edit.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool BoxShape() =>
        Picked is { } picked && Change(picked with { Shape = TileShapes.Box(Traced(picked, 0f), picked) });

    /// <summary>
    /// Moves corner <paramref name="corner"/> of the picked slice's drawn shape
    /// <paramref name="shape"/> to <paramref name="to"/>, in the slice's pixels from its top left
    /// corner, snapped to a whole pixel and kept inside it: one edit, or part of the one held.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool MoveCorner(int shape, int corner, Vector2 to) =>
        Reshape(shape, corners =>
        {
            if (corner < 0 || corner >= corners.Count)
            {
                return false;
            }

            corners[corner] = Snapped(to);
            return true;
        });

    /// <summary>
    /// Adds a corner at <paramref name="at"/>, snapped to a whole pixel and kept inside the slice,
    /// after corner <paramref name="after"/> of the picked slice's drawn shape <paramref name="shape"/>:
    /// one edit.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool AddCorner(int shape, int after, Vector2 at) =>
        Reshape(shape, corners =>
        {
            if (after < 0 || after >= corners.Count)
            {
                return false;
            }

            corners.Insert(after + 1, Snapped(at));
            return true;
        });

    /// <summary>
    /// Takes corner <paramref name="corner"/> out of the picked slice's drawn shape
    /// <paramref name="shape"/>: one edit. A shape of three corners goes whole, where the slice has
    /// another; its last is kept.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool RemoveCorner(int shape, int corner)
    {
        if (Picked is not { Shape.Kind: TileShapeKind.Drawn } picked || shape < 0 || shape >= picked.Shape.Shapes.Count)
        {
            return false;
        }

        List<IReadOnlyList<Vector2>> shapes = [.. picked.Shape.Shapes];
        if (shapes[shape].Count <= 3)
        {
            if (shapes.Count == 1)
            {
                Note = "a drawn shape keeps three corners";
                return false;
            }

            shapes.RemoveAt(shape);
            return Change(picked with { Shape = TileShape.Drawn(shapes) });
        }

        return Reshape(shape, corners =>
        {
            if (corner < 0 || corner >= corners.Count)
            {
                return false;
            }

            corners.RemoveAt(corner);
            return true;
        });
    }

    /// <summary>Has <paramref name="change"/> change the corners of the picked slice's drawn shape <paramref name="shape"/>.</summary>
    private bool Reshape(int shape, Func<List<Vector2>, bool> change)
    {
        if (Picked is not { Shape.Kind: TileShapeKind.Drawn } picked || shape < 0 || shape >= picked.Shape.Shapes.Count)
        {
            return false;
        }

        List<Vector2> corners = [.. picked.Shape.Shapes[shape]];
        if (!change(corners))
        {
            return false;
        }

        List<IReadOnlyList<Vector2>> shapes = [.. picked.Shape.Shapes];
        shapes[shape] = corners;
        return Change(picked with { Shape = TileShape.Drawn(shapes) });
    }

    /// <summary>A point of the picked slice, in its pixels from its top left corner, at the nearest whole pixel inside it.</summary>
    private Vector2 Snapped(Vector2 point) =>
        Picked is { } picked && float.IsFinite(point.X) && float.IsFinite(point.Y)
            ? Vector2.Clamp(new Vector2(MathF.Round(point.X), MathF.Round(point.Y)), Vector2.Zero, new Vector2(picked.Width, picked.Height))
            : Vector2.Zero;

    /// <summary>What of <paramref name="slice"/> shows in the picture, traced once a picture.</summary>
    private IReadOnlyList<IReadOnlyList<Vector2>> Traced(SpriteSlice slice, float smoothing)
    {
        var key = (slice.X, slice.Y, slice.Width, slice.Height, smoothing);
        if (!_traced.TryGetValue(key, out IReadOnlyList<IReadOnlyList<Vector2>>? loops))
        {
            loops = TileShapes.Traced(Picture, slice, smoothing);
            _traced[key] = loops;
        }

        return loops;
    }

    /// <summary>
    /// Begins an edit that lasts - a drag - whose changes are taken back together; until
    /// <see cref="Release"/>.
    /// </summary>
    public void Hold()
    {
        if (!_held && Path is not null)
        {
            Step();
            _held = true;
        }
    }

    /// <summary>Ends the edit begun by <see cref="Hold"/>; one that changed nothing leaves nothing to take back.</summary>
    public void Release()
    {
        if (!_held)
        {
            return;
        }

        _held = false;
        if (_undone.Count > 0 && _undone[^1].SequenceEqual(_slices))
        {
            _undone.RemoveAt(_undone.Count - 1);
            Notify(nameof(CanUndo));
        }
    }

    /// <summary>Takes back the last edit.</summary>
    public void Undo() => Swap(_undone, _redone);

    /// <summary>Does the last edit taken back again.</summary>
    public void Redo() => Swap(_redone, _undone);

    /// <summary>
    /// Writes the slices into the image's sidecar - the image cut Multiple where it has slices - and
    /// tells the world, every sprite drawing one staying on it.
    /// </summary>
    /// <returns>Whether it was written; <see cref="Note"/> says why where it was not.</returns>
    public bool Save()
    {
        if (Path is null || !Changed)
        {
            return false;
        }

        AssetDatabase database = _database();
        SpriteMode mode = _slices.Count > 0 ? SpriteMode.Multiple : database.SpritesOf(Path).Mode;
        var sheet = new SpriteSheet(mode, Width, Height, [.. _slices]);
        if (!database.SetSprites(Path, sheet))
        {
            Note = database.Notes.Count > 0 ? database.Notes[^1] : $"{Path} could not be written";
            return false;
        }

        _saved = sheet;
        _textures?.TellSheet(Path);
        Applied?.Invoke(Path);
        Note = "written";
        Notify(nameof(Changed));
        return true;
    }

    /// <summary>Puts the slices back to what the sidecar says. The same thing Revert does.</summary>
    public void Restore()
    {
        if (Path is null)
        {
            return;
        }

        Step();
        _slices.Clear();
        _slices.AddRange(_saved.Slices);
        Note = string.Empty;
        Edited();
    }

    /// <summary>
    /// The pivot a point of a slice would be, as a sprite's Pivot says one - zero at its middle, a
    /// half at an edge, up being up - kept to one of the nine places it is within
    /// <paramref name="near"/> pixels of.
    /// </summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The point, in the image's pixels from its left.</param>
    /// <param name="y">From its top.</param>
    /// <param name="near">How near a place keeps it, in the image's pixels.</param>
    public static Vector2 PivotAt(SpriteSlice slice, float x, float y, float near)
    {
        var pivot = new Vector2(((x - slice.X) / slice.Width) - 0.5f, 0.5f - ((y - slice.Y) / slice.Height));
        foreach ((_, double px, double py) in PivotRow.Places)
        {
            var place = new Vector2((float)px, (float)py);
            float dx = (pivot.X - place.X) * slice.Width;
            float dy = (pivot.Y - place.Y) * slice.Height;
            if ((dx * dx) + (dy * dy) <= near * near)
            {
                return place;
            }
        }

        return pivot;
    }

    /// <summary>Where a slice's pivot is in the image, in its pixels.</summary>
    public static Vector2 PivotPoint(SpriteSlice slice) =>
        new(slice.X + ((slice.Pivot.X + 0.5f) * slice.Width), slice.Y + ((0.5f - slice.Pivot.Y) * slice.Height));

    private SpriteSlice? Find(ulong id)
    {
        foreach (SpriteSlice slice in _slices)
        {
            if (slice.Id == id)
            {
                return slice;
            }
        }

        return null;
    }

    /// <summary>A rectangle kept inside the image, in whole pixels; null for one less than a pixel each way once it is.</summary>
    private (int X, int Y, int Width, int Height)? Fit(int x, int y, int width, int height)
    {
        if (width < 0)
        {
            (x, width) = (x + width, -width);
        }

        if (height < 0)
        {
            (y, height) = (y + height, -height);
        }

        int left = Math.Clamp(x, 0, Width);
        int top = Math.Clamp(y, 0, Height);
        int right = Math.Clamp(x + width, 0, Width);
        int bottom = Math.Clamp(y + height, 0, Height);
        return right - left >= 1 && bottom - top >= 1 ? (left, top, right - left, bottom - top) : null;
    }

    /// <summary>Grid by Cell Count's cell: the image less the offset and paddings, shared out.</summary>
    private (int Width, int Height) CountedCell()
    {
        int columns = Math.Max(1, (int)CellCount.X);
        int rows = Math.Max(1, (int)CellCount.Y);
        return (
            Math.Max(1, (Width - (int)Offset.X - ((columns - 1) * (int)Padding.X)) / columns),
            Math.Max(1, (Height - (int)Offset.Y - ((rows - 1) * (int)Padding.Y)) / rows));
    }

    /// <summary>The cells of a grid of cells this size wholly inside the image, a row at a time from the top, those with nothing in them left out unless they are kept.</summary>
    private List<(int X, int Y, int Width, int Height)> Grid((int Width, int Height) cell)
    {
        var cells = new List<(int, int, int, int)>();
        if (cell.Width < 1 || cell.Height < 1)
        {
            return cells;
        }

        int stepX = cell.Width + Math.Max(0, (int)Padding.X);
        int stepY = cell.Height + Math.Max(0, (int)Padding.Y);
        for (int y = Math.Max(0, (int)Offset.Y); y + cell.Height <= Height; y += stepY)
        {
            for (int x = Math.Max(0, (int)Offset.X); x + cell.Width <= Width; x += stepX)
            {
                if (KeepEmpty || Holds(x, y, cell.Width, cell.Height))
                {
                    cells.Add((x, y, cell.Width, cell.Height));
                }
            }
        }

        return cells;
    }

    /// <summary>Whether any pixel of a rectangle of the image is not clear, read from its picture.</summary>
    private bool Holds(int x, int y, int width, int height)
    {
        if (Picture is not { } picture || Width == 0 || Height == 0)
        {
            return true;
        }

        float scaleX = (float)picture.Width / Width;
        float scaleY = (float)picture.Height / Height;
        int left = (int)(x * scaleX), right = Math.Max(left + 1, (int)MathF.Ceiling((x + width) * scaleX));
        int top = (int)(y * scaleY), bottom = Math.Max(top + 1, (int)MathF.Ceiling((y + height) * scaleY));
        for (int py = top; py < Math.Min(bottom, (int)picture.Height); py++)
        {
            for (int px = left; px < Math.Min(right, (int)picture.Width); px++)
            {
                if (picture.Pixels[((py * (int)picture.Width) + px) * 4 + 3] != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The old slice a new rectangle takes the place of: the one of those not taken yet that it
    /// overlaps most, where that is most of the old one or most of the new.
    /// </summary>
    private static SpriteSlice? Covered(List<SpriteSlice> was, int x, int y, int width, int height, HashSet<ulong> taken)
    {
        SpriteSlice? best = null;
        long most = 0;
        foreach (SpriteSlice old in was)
        {
            if (taken.Contains(old.Id))
            {
                continue;
            }

            long across = Math.Max(0, Math.Min(x + width, old.X + old.Width) - Math.Max(x, old.X));
            long down = Math.Max(0, Math.Min(y + height, old.Y + old.Height) - Math.Max(y, old.Y));
            long shared = across * down;
            long smaller = Math.Min((long)width * height, (long)old.Width * old.Height);
            if (shared * 2 > smaller && shared > most)
            {
                (best, most) = (old, shared);
            }
        }

        return best;
    }

    /// <summary>What the image's slices are named after: its file's name, <c>coins</c>.</summary>
    private string Stem => System.IO.Path.GetFileNameWithoutExtension(Path) is { Length: > 0 } stem ? stem : "slice";

    /// <summary>Whether <paramref name="name"/> is one a cut gave, <c>coins_3</c>, rather than one typed.</summary>
    private static bool Numbered(string name, string stem) =>
        name.Length > stem.Length + 1
        && name.StartsWith(stem, StringComparison.Ordinal)
        && name[stem.Length] == '_'
        && name.AsSpan(stem.Length + 1).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>The image's name and the first number none of <paramref name="slices"/> is called by: <c>coins_3</c>.</summary>
    private string NextName(IEnumerable<SpriteSlice> slices)
    {
        string stem = Stem;
        var names = new HashSet<string>(slices.Select(slice => slice.Name).Concat(_slices.Select(slice => slice.Name)), StringComparer.Ordinal);
        int number = 0;
        while (names.Contains($"{stem}_{number}"))
        {
            number++;
        }

        return $"{stem}_{number}";
    }

    private string SourceOf(string path) =>
        System.IO.Path.Combine(_database().Root, path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>Keeps the slices as they are, for an edit about to be made to be taken back to them.</summary>
    private void Step()
    {
        _undone.Add([.. _slices]);
        if (_undone.Count > Depth)
        {
            _undone.RemoveAt(0);
        }

        _redone.Clear();
        Notify(nameof(CanUndo));
        Notify(nameof(CanRedo));
    }

    private void Swap(List<List<SpriteSlice>> from, List<List<SpriteSlice>> to)
    {
        if (from.Count == 0 || _held)
        {
            return;
        }

        to.Add([.. _slices]);
        _slices.Clear();
        _slices.AddRange(from[^1]);
        from.RemoveAt(from.Count - 1);
        Notify(nameof(CanUndo));
        Notify(nameof(CanRedo));
        Edited();
    }

    private void Edited()
    {
        Notify(nameof(Slices));
        Notify(nameof(Picked));
        Notify(nameof(Changed));
    }
}
