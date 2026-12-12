using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// An image an importer makes (<see cref="ImportContext.AddImage"/>): its pixels, how it is imported -
/// as a texture's settings say, with each platform's compression as for any texture - and, for a
/// sprite sheet, the slices it is cut into.
/// </summary>
/// <remarks>
/// <para>
/// Its settings are the importer's: the Inspector shows them and has none of its own, so one an artist
/// should choose belongs in the importer's settings struct (<see cref="ImportSettingsAttribute"/>).
/// </para>
/// </remarks>
/// <code>
/// var sheet = ImportedImage.Read(context.Beside("hero.png"));
/// sheet.Filter = ImportFilter.Point;
/// sheet.Slice("Run0", 0, 0, 32, 32);
/// sheet.Slice("Run1", 32, 0, 32, 32);
/// context.AddImage("Sheet", sheet);
/// </code>
public sealed class ImportedImage
{
    private readonly List<SpriteSlice> _slices = [];
    private ImportTextureType _type;

    /// <summary>An image of <paramref name="pixels"/>, <paramref name="width"/> by <paramref name="height"/>.</summary>
    /// <param name="width">How many pixels across.</param>
    /// <param name="height">How many down.</param>
    /// <param name="pixels">Its rows from its top, each pixel red, green, blue and alpha, a byte each, its alpha not multiplied in: four bytes a pixel.</param>
    /// <exception cref="ArgumentException">A size of none, or pixels not four bytes for each of it.</exception>
    public ImportedImage(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0 || (long)width * height * 4 != pixels.LongLength)
        {
            throw new ArgumentException($"an image {width} x {height} pixels is four bytes a pixel, not {pixels.Length} bytes", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>How many pixels across.</summary>
    public int Width { get; }

    /// <summary>How many down.</summary>
    public int Height { get; }

    /// <summary>Its pixels, as <see cref="ImportedImage(int, int, byte[])"/> takes them, for the importer to change before it adds it.</summary>
    public byte[] Pixels { get; }

    /// <summary>Whether its bytes are colors (sRGB) or numbers; see <see cref="ImportColor"/>.</summary>
    public ImportColor Color { get; set; }

    /// <summary>How it is sampled between its pixels: <see cref="ImportFilter.Point"/> keeps pixel art sharp.</summary>
    public ImportFilter Filter { get; set; }

    /// <summary>What it shows past its edges.</summary>
    public ImportWrap Wrap { get; set; }

    /// <summary>Whether smaller copies of it are made for drawing it far away.</summary>
    public ImportMipmaps Mipmaps { get; set; }

    /// <summary>The longest side it is imported at, a power of two, or zero for <see cref="ImportSettings.DefaultMaxSize"/>.</summary>
    public uint MaxSize { get; set; }

    /// <summary>How hard each platform's compression works on it.</summary>
    public ImportCompression Compression { get; set; }

    /// <summary>What it is for: a picture, a normal map, a sprite or one channel; <see cref="Slice"/> makes it a sprite.</summary>
    /// <exception cref="ArgumentException">A cubemap, which an importer makes of none, or anything but a sprite for an image it slices.</exception>
    public ImportTextureType Type
    {
        get => _type;
        set
        {
            if (value == ImportTextureType.Cubemap || (_slices.Count > 0 && value != ImportTextureType.Sprite))
            {
                throw new ArgumentException($"an image an importer makes is no {value}{(_slices.Count > 0 ? " once it is sliced: a sliced image is a sprite" : string.Empty)}", nameof(value));
            }

            _type = value;
        }
    }

    /// <summary>How many of its pixels make a world unit as a sprite draws it; see <see cref="SpriteSheet.PixelsPerUnit"/>.</summary>
    public float PixelsPerUnit { get; set; } = SpriteSheet.DefaultPixelsPerUnit;

    /// <summary>The slices it is cut into, in order.</summary>
    public IReadOnlyList<SpriteSlice> Slices => _slices;

    /// <summary>
    /// Cuts a slice of it, named <paramref name="name"/>, which makes it a sprite: a Sprite Renderer can
    /// draw the slice, the Project panel shows it under its image, and it has a key of its own.
    /// </summary>
    /// <param name="name">What it is called, among its image's slices: <c>Run0</c>.</param>
    /// <param name="x">Its left edge, in pixels from the image's left.</param>
    /// <param name="y">Its top edge, in pixels from the image's top.</param>
    /// <param name="width">How wide.</param>
    /// <param name="height">How tall.</param>
    /// <param name="pivot">What it turns about and is placed by: zero at its middle, a half at an edge, up being up.</param>
    /// <param name="border">How far in from each side a Sliced sprite's corners reach, in pixels: left, top, right, bottom.</param>
    /// <exception cref="ArgumentException">A name of nothing or one used already, or a rectangle not inside the image.</exception>
    public void Slice(string name, int x, int y, int width, int height, Vector2 pivot = default, Vector4 border = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_slices.Any(slice => slice.Name == name))
        {
            throw new ArgumentException($"the image has a slice called {name} already", nameof(name));
        }

        if (width <= 0 || height <= 0 || x < 0 || y < 0 || x + width > Width || y + height > Height)
        {
            throw new ArgumentException($"{name}, {width} x {height} at {x}, {y}, is not inside the image, {Width} x {Height}", nameof(name));
        }

        _slices.Add(new SpriteSlice(IdOf(name), name, x, y, width, height, pivot, border));
        _type = ImportTextureType.Sprite;
    }

    /// <summary>
    /// The picture file at <paramref name="fullPath"/> - a PNG, JPEG, TGA, BMP or WebP - as an image of
    /// its pixels; one beside the file imported is read through <see cref="ImportContext.Beside"/>, so a
    /// change to it imports the file again.
    /// </summary>
    /// <exception cref="AbyssException">It cannot be read, or is no picture.</exception>
    public static unsafe ImportedImage Read(string fullPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        uint width;
        uint height;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_picture_size(fullPath, &width, &height));
        byte[] pixels = new byte[checked((long)width * height * 4)];
        fixed (byte* output = pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_picture_pixels(fullPath, output, (ulong)pixels.LongLength));
        }

        return new ImportedImage((int)width, (int)height, pixels);
    }

    /// <summary>How it is imported, as a texture's settings.</summary>
    internal ImportSettings Settings => new(default, Color, Filter, Wrap, Mipmaps, MaxSize: MaxSize, TextureType: Type, Compression: Compression);

    /// <summary>What a sprite draws of it.</summary>
    internal SpriteSheet Sheet => new(_slices.Count > 0 ? SpriteMode.Multiple : SpriteMode.Single, Width, Height, [.. _slices]) { PixelsPerUnit = PixelsPerUnit };

    /// <summary>Writes it to <paramref name="path"/> as a PNG.</summary>
    internal unsafe void WritePng(string path)
    {
        fixed (byte* held = Pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_picture_write_png(path, held, (ulong)Pixels.LongLength, (uint)Width, (uint)Height));
        }
    }

    /// <summary>
    /// A slice's identity, made of its name, so it is the same however often the file is imported:
    /// FNV-1a over its UTF-8, never zero.
    /// </summary>
    internal static ulong IdOf(string name)
    {
        ulong hash = 0xCBF29CE484222325;
        foreach (byte b in Encoding.UTF8.GetBytes(name))
        {
            hash = (hash ^ b) * 0x100000001B3;
        }

        return hash == 0 ? 1 : hash;
    }
}

/// <summary>
/// What the editor keeps of an image an importer made, beside it in the cache: its size, the settings
/// it was imported with, and what a sprite draws of it - what the world is told, the Inspector shows
/// and a build packs it with.
/// </summary>
/// <param name="Width">How many pixels across.</param>
/// <param name="Height">How many down.</param>
/// <param name="Settings">How it was imported.</param>
/// <param name="Sheet">Its Pixels Per Unit and its slices.</param>
/// <param name="Made">What its import for this computer's GPUs made - its size, mipmaps and format - which its preview says; null where it was not kept.</param>
public sealed record ImportedImageInfo(int Width, int Height, ImportSettings Settings, SpriteSheet Sheet, ImportedTexture? Made = null)
{
    /// <summary>It as JSON, as <see cref="Read"/> reads it.</summary>
    public string ToJson() => JsonFiles.Text(writer =>
    {
        writer.WriteStartObject();
        writer.WriteNumber("width", Width);
        writer.WriteNumber("height", Height);
        writer.WriteString("color", Settings.Color.ToString());
        writer.WriteString("filter", Settings.Filter.ToString());
        writer.WriteString("wrap", Settings.Wrap.ToString());
        writer.WriteString("mipmaps", Settings.Mipmaps.ToString());
        writer.WriteNumber("maxSize", Settings.MaxSize);
        writer.WriteString("compression", Settings.Compression.ToString());
        writer.WriteString("type", Settings.TextureType.ToString());
        if (Made is { } made)
        {
            writer.WriteStartObject("made");
            writer.WriteNumber("width", made.Width);
            writer.WriteNumber("height", made.Height);
            writer.WriteNumber("levels", made.Levels);
            writer.WriteString("format", made.Format.ToString());
            writer.WriteNumber("bytes", made.Bytes);
            writer.WriteEndObject();
        }

        // As a sidecar's import block keeps it, so a sheet reads it as it reads any.
        writer.WriteStartObject("import");
        Sheet.Write(writer);
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary>What <see cref="ToJson"/> wrote, or null where <paramref name="json"/> is not that.</summary>
    /// <param name="json">The JSON.</param>
    /// <param name="path">The image's path, <c>art/hero.ase#Sheet</c>, which what is said of its slices names.</param>
    public static ImportedImageInfo? Read(string json, string path)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            JsonElement root = read.RootElement;
            var settings = new ImportSettings(
                default,
                Enum.Parse<ImportColor>(root.GetProperty("color").GetString()!),
                Enum.Parse<ImportFilter>(root.GetProperty("filter").GetString()!),
                Enum.Parse<ImportWrap>(root.GetProperty("wrap").GetString()!),
                Enum.Parse<ImportMipmaps>(root.GetProperty("mipmaps").GetString()!),
                MaxSize: root.GetProperty("maxSize").GetUInt32(),
                TextureType: Enum.Parse<ImportTextureType>(root.GetProperty("type").GetString()!),
                Compression: Enum.Parse<ImportCompression>(root.GetProperty("compression").GetString()!));
            SpriteSheet sheet = SpriteSheet.Read(root, path, []);
            int width = root.GetProperty("width").GetInt32();
            int height = root.GetProperty("height").GetInt32();
            ImportedTexture? made = root.TryGetProperty("made", out JsonElement texture)
                ? new ImportedTexture(
                    texture.GetProperty("width").GetUInt32(),
                    texture.GetProperty("height").GetUInt32(),
                    texture.GetProperty("levels").GetUInt32(),
                    Enum.Parse<ImportedFormat>(texture.GetProperty("format").GetString()!),
                    texture.GetProperty("bytes").GetUInt64(),
                    (uint)width,
                    (uint)height)
                : null;
            return new ImportedImageInfo(width, height, settings, sheet, made);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    /// <summary>What the world is told of it as a sprite: what <see cref="World.UseSpriteSheet"/> takes.</summary>
    public string SheetJson => Sheet.EngineJson(Width, Height);
}
