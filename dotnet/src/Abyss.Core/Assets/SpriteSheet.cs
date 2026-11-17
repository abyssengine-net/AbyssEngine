using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How an image of the Sprite type is drawn: whole, or cut into slices — its Sprite Mode.</summary>
public enum SpriteMode
{
    /// <summary>Whole: a sprite drawing it draws all of it.</summary>
    Single,

    /// <summary>Cut into slices, each drawn by a sprite of its own.</summary>
    Multiple,
}

/// <summary>
/// How Physics 2D's Tilemap Collider 2D meets a tile of a slice: as solid ground, not at all, or as
/// a one-way platform met from above alone. Kept with the slice in its image's sidecar.
/// </summary>
public enum TileCollision
{
    /// <summary>Met from every side: ground, a wall.</summary>
    Solid,

    /// <summary>Not met at all: a background tile, grass, a torch.</summary>
    None,

    /// <summary>Met from above alone: a platform jumped up through and landed on.</summary>
    OneWay,
}

/// <summary>What of its cell a tile of a slice fills: all of it, what of its art shows, or shapes drawn on it.</summary>
public enum TileShapeKind
{
    /// <summary>The whole cell.</summary>
    Full,

    /// <summary>What of the slice's art shows, its pixels whose alpha is above a tenth, outlined.</summary>
    Traced,

    /// <summary>Shapes drawn on the slice by hand, each filled.</summary>
    Drawn,
}

/// <summary>
/// What of its cell a tile of a slice fills, as Physics 2D's Tilemap Collider 2D meets it and a
/// Shadow Caster 2D casts from it: the whole cell, what of the slice's art shows — its stair steps
/// straightened up to <see cref="Smoothing"/> pixels — or shapes drawn on it, their corners in the
/// slice's pixels from its top left corner down. Kept with the slice in its image's sidecar, only
/// where it is not Full.
/// </summary>
/// <param name="Kind">Full, Traced or Drawn.</param>
/// <param name="Smoothing">Traced: how far from a straight line a corner may be, in pixels, and be straightened.</param>
/// <param name="Shapes">Drawn: each shape's corners.</param>
public sealed record TileShape(TileShapeKind Kind, float Smoothing, IReadOnlyList<IReadOnlyList<Vector2>> Shapes)
{
    /// <summary>How far a Traced shape is straightened where its sidecar says nothing: steps of a pixel.</summary>
    public const float DefaultSmoothing = 1f;

    /// <summary>The whole cell.</summary>
    public static TileShape Full { get; } = new(TileShapeKind.Full, DefaultSmoothing, []);

    /// <summary>What of the slice's art shows, straightened by <paramref name="smoothing"/> pixels.</summary>
    public static TileShape Traced(float smoothing = DefaultSmoothing) => new(TileShapeKind.Traced, smoothing, []);

    /// <summary>The shapes <paramref name="shapes"/>, each its corners in the slice's pixels from its top left corner down.</summary>
    public static TileShape Drawn(IEnumerable<IEnumerable<Vector2>> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return new(TileShapeKind.Drawn, DefaultSmoothing, [.. shapes.Select(shape => (IReadOnlyList<Vector2>)[.. shape])]);
    }

    /// <inheritdoc/>
    public bool Equals(TileShape? other) =>
        other is not null && Kind == other.Kind && Kind switch
        {
            TileShapeKind.Traced => Smoothing == other.Smoothing,
            TileShapeKind.Drawn => Shapes.Count == other.Shapes.Count
                && Shapes.Zip(other.Shapes).All(pair => pair.First.SequenceEqual(pair.Second)),
            _ => true,
        };

    /// <inheritdoc/>
    public override int GetHashCode() => Kind switch
    {
        TileShapeKind.Traced => HashCode.Combine(Kind, Smoothing),
        TileShapeKind.Drawn => HashCode.Combine(Kind, Shapes.Count, Shapes.Sum(shape => shape.Count)),
        _ => Kind.GetHashCode(),
    };
}

/// <summary>
/// One slice of an image cut into sprites: what finds it, what it is called, its rectangle of the
/// image in pixels from its top left corner, its pivot and its border.
/// </summary>
/// <param name="Id">What finds it whatever it is called and wherever it is in the list; never zero.</param>
/// <param name="Name">What it is called.</param>
/// <param name="X">Its left edge, in the image's pixels from its left.</param>
/// <param name="Y">Its top edge, in pixels from the image's top.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How tall.</param>
/// <param name="Pivot">What it turns about and is placed by, as a sprite's Pivot says one: zero at its middle, a half at an edge, up being up.</param>
/// <param name="Border">How far in from each side a Sliced sprite's corners reach, in pixels: left, top, right, bottom.</param>
public readonly record struct SpriteSlice(ulong Id, string Name, int X, int Y, int Width, int Height, Vector2 Pivot, Vector4 Border)
{
    private readonly TileShape? _shape;

    /// <summary>How Physics 2D meets a tile of it, where a Tilemap draws it: solid unless said otherwise.</summary>
    public TileCollision Collision { get; init; }

    /// <summary>What of its cell a tile of it fills, where a Tilemap draws it: all of it unless said otherwise.</summary>
    public TileShape Shape
    {
        get => _shape ?? TileShape.Full;
        init => _shape = value is null || value.Kind == TileShapeKind.Full ? null : value;
    }

    /// <summary>Its identity as a scene and a sidecar write it: sixteen hexadecimal digits.</summary>
    public string IdText => Id.ToString("x16", CultureInfo.InvariantCulture);

    /// <summary>Whether a point of the image, in its pixels, is in it.</summary>
    public bool Holds(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;

    /// <summary>A new identity no slice is likely ever to have had: random, and never zero.</summary>
    public static ulong NewId()
    {
        Span<byte> bytes = stackalloc byte[8];
        ulong id;
        do
        {
            Digests.Fill(bytes);
            id = BitConverter.ToUInt64(bytes);
        }
        while (id == 0);

        return id;
    }

    /// <summary>The identity sixteen hexadecimal digits write, or null where they do not, or write zero.</summary>
    public static ulong? ParseId(string? text) =>
        text is { Length: 16 } && ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong id) && id != 0
            ? id
            : null;
}

/// <summary>
/// An image's Sprite Mode and its slices, as its sidecar keeps them: what the Sprite Editor cuts it
/// into, what the editor tells the world (<see cref="World.UseSpriteSheet"/>), and what a build packs
/// beside the image.
/// </summary>
/// <remarks>
/// Kept in the image's import block (<c>"spriteMode": "multiple"</c>, the source's size as cut,
/// <c>"spriteSize": [w, h]</c>, and <c>"slices"</c>, each its identity, name, rectangle, pivot and
/// border), and only where it says something.
/// </remarks>
/// <param name="Mode">Whole, or cut.</param>
/// <param name="Width">How wide the source was as it was cut.</param>
/// <param name="Height">How tall.</param>
/// <param name="Slices">The slices, in the order sprites find them in.</param>
public sealed record SpriteSheet(SpriteMode Mode, int Width, int Height, IReadOnlyList<SpriteSlice> Slices)
{
    /// <summary>How many of an image's pixels make a world unit where its sidecar says nothing.</summary>
    public const float DefaultPixelsPerUnit = 100f;

    /// <summary>Whole, and no slices: what an image nobody cut has.</summary>
    public static SpriteSheet None { get; } = new(SpriteMode.Single, 0, 0, []);

    /// <summary>
    /// How many of the source image's pixels make one world unit as a sprite draws it — its Pixels Per
    /// Unit: at 100, a 64-pixel sprite is 0.64 units across, and a unit is a meter to Physics 2D.
    /// </summary>
    public float PixelsPerUnit { get; init; } = DefaultPixelsPerUnit;

    /// <summary>Whether it says nothing an image nobody cut does not.</summary>
    public bool SaysNothing => Mode == SpriteMode.Single && Slices.Count == 0 && PixelsPerUnit == DefaultPixelsPerUnit;

    /// <summary>Whether it is cut into slices a sprite can draw: Multiple, with at least one.</summary>
    public bool Cut => Mode == SpriteMode.Multiple && Slices.Count > 0;

    /// <summary>The slice of identity <paramref name="id"/>, or null.</summary>
    public SpriteSlice? Slice(ulong id)
    {
        foreach (SpriteSlice slice in Slices)
        {
            if (slice.Id == id)
            {
                return slice;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Equals(SpriteSheet? other) =>
        other is not null && Mode == other.Mode && Width == other.Width && Height == other.Height && PixelsPerUnit == other.PixelsPerUnit
        && Slices.SequenceEqual(other.Slices);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Mode, Width, Height, PixelsPerUnit, Slices.Count);

    /// <summary>
    /// What the world is told of an image of the Sprite type, for a source now <paramref name="width"/>
    /// by <paramref name="height"/> — or of a size not known, at zero, which the engine takes as the
    /// size it loads — as the engine reads it (<c>abyss_core::sprite::sheet::Sheet::parse</c>): its
    /// Pixels Per Unit, and where it is cut the slices that still fit in it.
    /// </summary>
    public string EngineJson(int width, int height)
    {
        bool sized = width > 0 && height > 0;
        SpriteSlice[] fits = Cut && sized
            ? [.. Slices.Where(slice => slice.Width > 0 && slice.Height > 0 && slice.X >= 0 && slice.Y >= 0
                && slice.X + slice.Width <= width && slice.Y + slice.Height <= height)]
            : [];

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (sized)
            {
                WriteSize(writer, "size", width, height);
            }

            if (PixelsPerUnit != DefaultPixelsPerUnit)
            {
                writer.WriteNumber("pixelsPerUnit", PixelsPerUnit);
            }

            if (fits.Length > 0)
            {
                WriteSlices(writer, fits);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes what it says into a sidecar's import block, only where it says something.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        if (SaysNothing)
        {
            return;
        }

        if (Mode != SpriteMode.Single)
        {
            writer.WriteString("spriteMode", Mode.ToString().ToLowerInvariant());
        }

        if (PixelsPerUnit != DefaultPixelsPerUnit)
        {
            writer.WriteNumber("pixelsPerUnit", PixelsPerUnit);
        }

        if (Slices.Count > 0)
        {
            WriteSize(writer, "spriteSize", Width, Height);
            WriteSlices(writer, Slices);
        }
    }

    private static void WriteSize(Utf8JsonWriter writer, string name, int width, int height)
    {
        writer.WriteStartArray(name);
        writer.WriteNumberValue(width);
        writer.WriteNumberValue(height);
        writer.WriteEndArray();
    }

    private static void WriteSlices(Utf8JsonWriter writer, IEnumerable<SpriteSlice> slices)
    {
        writer.WriteStartArray("slices");
        foreach (SpriteSlice slice in slices)
        {
            writer.WriteStartObject();
            writer.WriteString("id", slice.IdText);
            writer.WriteString("name", slice.Name);
            writer.WriteStartArray("rect");
            writer.WriteNumberValue(slice.X);
            writer.WriteNumberValue(slice.Y);
            writer.WriteNumberValue(slice.Width);
            writer.WriteNumberValue(slice.Height);
            writer.WriteEndArray();

            if (slice.Pivot != Vector2.Zero)
            {
                writer.WriteStartArray("pivot");
                writer.WriteNumberValue(slice.Pivot.X);
                writer.WriteNumberValue(slice.Pivot.Y);
                writer.WriteEndArray();
            }

            if (slice.Border != Vector4.Zero)
            {
                writer.WriteStartArray("border");
                writer.WriteNumberValue(slice.Border.X);
                writer.WriteNumberValue(slice.Border.Y);
                writer.WriteNumberValue(slice.Border.Z);
                writer.WriteNumberValue(slice.Border.W);
                writer.WriteEndArray();
            }

            if (slice.Collision != TileCollision.Solid)
            {
                writer.WriteString("collision", slice.Collision == TileCollision.OneWay ? "oneWay" : "none");
            }

            WriteShape(writer, slice.Shape);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// A slice's shape, as the engine reads it: nothing for Full, <c>{"traced": {"smoothing": 1}}</c>,
    /// or <c>{"drawn": [[[x, y], …], …]}</c>.
    /// </summary>
    private static void WriteShape(Utf8JsonWriter writer, TileShape shape)
    {
        if (shape.Kind == TileShapeKind.Full)
        {
            return;
        }

        writer.WriteStartObject("shape");
        if (shape.Kind == TileShapeKind.Traced)
        {
            writer.WriteStartObject("traced");
            writer.WriteNumber("smoothing", shape.Smoothing);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteStartArray("drawn");
            foreach (IReadOnlyList<Vector2> corners in shape.Shapes)
            {
                writer.WriteStartArray();
                foreach (Vector2 corner in corners)
                {
                    writer.WriteStartArray();
                    writer.WriteNumberValue(corner.X);
                    writer.WriteNumberValue(corner.Y);
                    writer.WriteEndArray();
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// What a sidecar's import block says of an image's Sprite Mode and slices; whole and none where
    /// it says nothing, and a slice that cannot be read left out, said in the notes.
    /// </summary>
    internal static SpriteSheet Read(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import) || import.ValueKind != JsonValueKind.Object)
        {
            return None;
        }

        SpriteMode mode = SpriteMode.Single;
        if (import.TryGetProperty("spriteMode", out JsonElement named))
        {
            if (named.ValueKind == JsonValueKind.String && named.GetString() is "single" or "multiple")
            {
                mode = named.GetString() == "multiple" ? SpriteMode.Multiple : SpriteMode.Single;
            }
            else
            {
                notes.Add($"'{relative}' asks for a sprite mode of {named.GetRawText()}, which is not single or multiple");
            }
        }

        float pixelsPerUnit = DefaultPixelsPerUnit;
        if (import.TryGetProperty("pixelsPerUnit", out JsonElement perUnit))
        {
            if (perUnit.ValueKind == JsonValueKind.Number && perUnit.TryGetSingle(out float said) && float.IsFinite(said) && said > 0f)
            {
                pixelsPerUnit = said;
            }
            else
            {
                notes.Add($"'{relative}' asks for {perUnit.GetRawText()} pixels per unit, which is not a number above zero");
            }
        }

        if (!import.TryGetProperty("slices", out JsonElement listed))
        {
            return mode == SpriteMode.Single && pixelsPerUnit == DefaultPixelsPerUnit
                ? None
                : new SpriteSheet(mode, 0, 0, []) { PixelsPerUnit = pixelsPerUnit };
        }

        int width = 0, height = 0;
        if (import.TryGetProperty("spriteSize", out JsonElement size) && Numbers(size, 2) is [var w, var h] && w >= 1 && h >= 1)
        {
            (width, height) = ((int)w, (int)h);
        }
        else
        {
            notes.Add($"'{relative}' has slices but no size of the image they were cut from");
        }

        if (listed.ValueKind != JsonValueKind.Array)
        {
            notes.Add($"'{relative}' lists its slices with {listed.GetRawText()}, which is not a list");
            return new SpriteSheet(mode, width, height, []) { PixelsPerUnit = pixelsPerUnit };
        }

        var slices = new List<SpriteSlice>();
        var ids = new HashSet<ulong>();
        foreach (JsonElement slice in listed.EnumerateArray())
        {
            if (Slice(slice) is { } read && ids.Add(read.Id))
            {
                slices.Add(read);
            }
            else
            {
                notes.Add($"'{relative}' has a slice that cannot be read, or has an identity another has: {slice.GetRawText()}");
            }
        }

        return new SpriteSheet(mode, width, height, slices) { PixelsPerUnit = pixelsPerUnit };
    }

    private static SpriteSlice? Slice(JsonElement slice)
    {
        if (slice.ValueKind != JsonValueKind.Object
            || !slice.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String || SpriteSlice.ParseId(id.GetString()) is not { } known
            || !slice.TryGetProperty("name", out JsonElement name) || name.ValueKind != JsonValueKind.String
            || !slice.TryGetProperty("rect", out JsonElement rect) || Numbers(rect, 4) is not [var x, var y, var w, var h]
            || x < 0 || y < 0 || w < 1 || h < 1)
        {
            return null;
        }

        Vector2 pivot = slice.TryGetProperty("pivot", out JsonElement at) && Numbers(at, 2) is [var px, var py]
            ? new Vector2((float)px, (float)py)
            : Vector2.Zero;
        Vector4 border = slice.TryGetProperty("border", out JsonElement sides) && Numbers(sides, 4) is [var l, var t, var r, var b]
            ? new Vector4((float)l, (float)t, (float)r, (float)b)
            : Vector4.Zero;

        TileCollision collision = slice.TryGetProperty("collision", out JsonElement met) && met.ValueKind == JsonValueKind.String
            ? met.GetString() switch
            {
                "none" => TileCollision.None,
                "oneWay" => TileCollision.OneWay,
                _ => TileCollision.Solid,
            }
            : TileCollision.Solid;

        TileShape shape = slice.TryGetProperty("shape", out JsonElement filled) ? ShapeOf(filled, (float)w, (float)h) : TileShape.Full;

        return new SpriteSlice(known, name.GetString()!, (int)x, (int)y, (int)w, (int)h, pivot, border) { Collision = collision, Shape = shape };
    }

    /// <summary>
    /// A slice's shape as its sidecar says it, for a slice <paramref name="width"/> by
    /// <paramref name="height"/>: Full where it cannot be read, a smoothing not a number at or above
    /// zero the default, a drawn shape of fewer than three corners left out, and a corner past the
    /// slice at its side.
    /// </summary>
    private static TileShape ShapeOf(JsonElement shape, float width, float height)
    {
        if (shape.ValueKind != JsonValueKind.Object)
        {
            return TileShape.Full;
        }

        if (shape.TryGetProperty("traced", out JsonElement traced) && traced.ValueKind == JsonValueKind.Object)
        {
            return TileShape.Traced(
                traced.TryGetProperty("smoothing", out JsonElement smoothing) && smoothing.ValueKind == JsonValueKind.Number
                && smoothing.TryGetSingle(out float said) && float.IsFinite(said) && said >= 0f
                    ? said
                    : TileShape.DefaultSmoothing);
        }

        if (!shape.TryGetProperty("drawn", out JsonElement drawn) || drawn.ValueKind != JsonValueKind.Array)
        {
            return TileShape.Full;
        }

        var shapes = new List<Vector2[]>();
        foreach (JsonElement corners in drawn.EnumerateArray())
        {
            if (corners.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            Vector2[] read = [.. corners.EnumerateArray()
                .Select(corner => Numbers(corner, 2))
                .OfType<double[]>()
                .Select(xy => Vector2.Clamp(new Vector2((float)xy[0], (float)xy[1]), Vector2.Zero, new Vector2(width, height)))];
            if (read.Length >= 3 && read.Length == corners.GetArrayLength())
            {
                shapes.Add(read);
            }
        }

        return shapes.Count > 0 ? TileShape.Drawn(shapes) : TileShape.Full;
    }

    /// <summary>A list of <paramref name="count"/> numbers, or null.</summary>
    private static double[]? Numbers(JsonElement list, int count)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() != count)
        {
            return null;
        }

        var read = new double[count];
        int at = 0;
        foreach (JsonElement number in list.EnumerateArray())
        {
            if (number.ValueKind != JsonValueKind.Number || !number.TryGetDouble(out read[at]) || !double.IsFinite(read[at]))
            {
                return null;
            }

            at++;
        }

        return read;
    }

    /// <summary>
    /// Tells <paramref name="world"/> the Pixels Per Unit of every image of the Sprite type, and the
    /// slices of each its project's sidecars say is cut, at the size it was cut from: what a game
    /// played from its folders does, reading its images from their sources. What could not be used is
    /// said, one line each, its sprites drawing the image whole.
    /// </summary>
    /// <param name="world">The game's world.</param>
    /// <param name="database">The game's files and what each sidecar says.</param>
    public static IReadOnlyList<string> UseAll(World world, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);

        List<string> problems = [];
        foreach ((string path, _) in database.Files)
        {
            SpriteSheet sheet = database.SpritesOf(path);
            if (database.SettingsOf(path).TextureType != ImportTextureType.Sprite)
            {
                continue;
            }

            string slices = sheet.EngineJson(sheet.Width, sheet.Height);

            try
            {
                world.UseSpriteSheet(path, slices);
            }
            catch (AbyssException refused)
            {
                problems.Add($"{path}'s slices could not be used, so its sprites draw it whole: {refused.Message}");
            }
        }

        return problems;
    }

    /// <summary>
    /// The loops round what shows of <paramref name="slice"/> of <paramref name="picture"/> — its
    /// pixels whose alpha is above a tenth — as a tile of it Traced is met, straightened by
    /// <paramref name="smoothing"/> pixels: each loop's corners in the slice's pixels from its top
    /// left corner down, anticlockwise round what shows as the picture is seen and clockwise round a
    /// hole. Takes no world.
    /// </summary>
    /// <exception cref="AbyssException">The slice reaches past the picture's source, or the smoothing is not a number at or above zero.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static unsafe IReadOnlyList<IReadOnlyList<Vector2>> Trace(SourcePicture picture, SpriteSlice slice, float smoothing)
    {
        ArgumentNullException.ThrowIfNull(picture);

        uint* sizes = stackalloc uint[4] { picture.Width, picture.Height, picture.SourceWidth, picture.SourceHeight };
        uint* rect = stackalloc uint[4] { (uint)slice.X, (uint)slice.Y, (uint)slice.Width, (uint)slice.Height };
        uint points;
        uint loops;
        fixed (byte* pixels = picture.Pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_sprite_trace(pixels, sizes, rect, smoothing, null, 0, null, 0, &points, &loops),
                nameof(AbyssFfi.abyss_sprite_trace));

            var corners = new float[points * 2];
            var counts = new uint[loops];
            fixed (float* written = corners)
            fixed (uint* each = counts)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_sprite_trace(pixels, sizes, rect, smoothing, written, points, each, loops, &points, &loops),
                    nameof(AbyssFfi.abyss_sprite_trace));
            }

            var traced = new List<IReadOnlyList<Vector2>>(counts.Length);
            int at = 0;
            foreach (uint count in counts)
            {
                var shape = new Vector2[count];
                for (int corner = 0; corner < shape.Length && at + 1 < corners.Length; corner++, at += 2)
                {
                    shape[corner] = new Vector2(corners[at], corners[at + 1]);
                }

                traced.Add(shape);
            }

            return traced;
        }
    }

    /// <summary>
    /// The rectangles round each island of the image file <paramref name="source"/> that is not
    /// clear, none narrower and shorter than <paramref name="least"/> pixels, in rows from the top,
    /// each from the left — what Automatic cuts an image into — and the image's size. Takes no world.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read or decoded.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static unsafe (IReadOnlyList<(int X, int Y, int Width, int Height)> Islands, int Width, int Height) Islands(string source, int least)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentOutOfRangeException.ThrowIfNegative(least);

        uint count;
        uint width;
        uint height;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_sprite_islands(source, (uint)least, null, 0, &count, &width, &height),
            nameof(AbyssFfi.abyss_sprite_islands));

        var quads = new uint[count * 4];
        fixed (uint* rects = quads)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_sprite_islands(source, (uint)least, rects, count, &count, &width, &height),
                nameof(AbyssFfi.abyss_sprite_islands));
        }

        var islands = new (int, int, int, int)[Math.Min(count, (uint)quads.Length / 4)];
        for (int at = 0; at < islands.Length; at++)
        {
            islands[at] = ((int)quads[at * 4], (int)quads[(at * 4) + 1], (int)quads[(at * 4) + 2], (int)quads[(at * 4) + 3]);
        }

        return (islands, (int)width, (int)height);
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives the world the slices of the image at <paramref name="path"/>, as
    /// <see cref="SpriteSheet.EngineJson"/> writes them, or takes them away with null: every sprite
    /// drawing one moved to where its slice now is, or drawing the whole image where it is gone, and
    /// a sprite waiting for them given its slice.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    /// <param name="json">Its slices, or null for none.</param>
    /// <exception cref="AbyssException">The slices cannot be read; the world keeps what it had.</exception>
    public void UseSpriteSheet(string path, string? json)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_sprite_use_sheet(_handle, path, json), nameof(AbyssFfi.abyss_sprite_use_sheet));
        }
    }
}
