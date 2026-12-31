using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What the GPU is given of an imported texture.</summary>
/// <remarks>The block formats are BC's, four by four texels a block, and ASTC's, a phone's, four by four to eight by eight in sixteen bytes, which the hardware decodes as it samples.</remarks>
public enum ImportedFormat : uint
{
    /// <summary>Four bytes a texel, sRGB-encoded color the hardware decodes.</summary>
    Rgba8Srgb = 1,

    /// <summary>Four bytes a texel, numbers a shader reads.</summary>
    Rgba8 = 2,

    /// <summary>One byte a texel, a single channel's numbers.</summary>
    R8 = 3,

    /// <summary>Eight bytes a block, opaque sRGB color.</summary>
    Bc1Srgb = 4,

    /// <summary>Eight bytes a block, opaque color as numbers.</summary>
    Bc1 = 5,

    /// <summary>Sixteen bytes a block, sRGB color and its alpha.</summary>
    Bc3Srgb = 6,

    /// <summary>Sixteen bytes a block, color and alpha as numbers.</summary>
    Bc3 = 7,

    /// <summary>Eight bytes a block, one channel.</summary>
    Bc4 = 8,

    /// <summary>Sixteen bytes a block, a normal map's X and Y, its Z made from them.</summary>
    Bc5 = 9,

    /// <summary>Sixteen bytes a block, sRGB color and alpha, nearer the picture than BC3.</summary>
    Bc7Srgb = 10,

    /// <summary>Sixteen bytes a block, color and alpha as numbers.</summary>
    Bc7 = 11,

    /// <summary>Sixteen bytes a block of four by four, sRGB color and alpha.</summary>
    Astc4x4Srgb = 12,

    /// <summary>Sixteen bytes a block of four by four, numbers.</summary>
    Astc4x4 = 13,

    /// <summary>Sixteen bytes a block of five by five, sRGB color and alpha.</summary>
    Astc5x5Srgb = 14,

    /// <summary>Sixteen bytes a block of five by five, numbers.</summary>
    Astc5x5 = 15,

    /// <summary>Sixteen bytes a block of six by six, sRGB color and alpha.</summary>
    Astc6x6Srgb = 16,

    /// <summary>Sixteen bytes a block of six by six, numbers.</summary>
    Astc6x6 = 17,

    /// <summary>Sixteen bytes a block of eight by eight, sRGB color and alpha.</summary>
    Astc8x8Srgb = 18,

    /// <summary>Sixteen bytes a block of eight by eight, numbers.</summary>
    Astc8x8 = 19,

    /// <summary>Four bytes a texel, light as three nine-bit numbers sharing a five-bit exponent, brighter than white kept: a cubemap's.</summary>
    Rgb9e5 = 20,
}

/// <summary>What an import made: its size, its mipmaps, its format and what it takes on the GPU.</summary>
/// <remarks>Laid out to match the engine's own <c>ImportedTexture</c>, forty bytes.</remarks>
/// <param name="Width">Its width, after its Max Size.</param>
/// <param name="Height">Its height, after its Max Size.</param>
/// <param name="Levels">How many mipmaps it has, its own size counted: one with none.</param>
/// <param name="Format">What the GPU is given.</param>
/// <param name="Bytes">How many bytes all its mipmaps take on the GPU.</param>
/// <param name="SourceWidth">Its source's width.</param>
/// <param name="SourceHeight">Its source's height.</param>
/// <param name="Depth">How many slices deep it is: one for a flat texture or a cubemap.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ImportedTexture(
    uint Width,
    uint Height,
    uint Levels,
    ImportedFormat Format,
    ulong Bytes,
    uint SourceWidth,
    uint SourceHeight,
    uint Depth = 1)
{
    /// <summary>The format as the inspector names it: <c>RGBA8 sRGB</c>, <c>BC1 sRGB</c>, <c>BC5 linear</c>, <c>ASTC 6x6 sRGB</c>.</summary>
    public string FormatName => Format switch
    {
        ImportedFormat.Rgba8Srgb => "RGBA8 sRGB",
        ImportedFormat.Rgba8 => "RGBA8 linear",
        ImportedFormat.R8 => "R8 linear",
        ImportedFormat.Bc1Srgb => "BC1 sRGB",
        ImportedFormat.Bc1 => "BC1 linear",
        ImportedFormat.Bc3Srgb => "BC3 sRGB",
        ImportedFormat.Bc3 => "BC3 linear",
        ImportedFormat.Bc4 => "BC4 linear",
        ImportedFormat.Bc5 => "BC5 linear",
        ImportedFormat.Bc7Srgb => "BC7 sRGB",
        ImportedFormat.Bc7 => "BC7 linear",
        ImportedFormat.Astc4x4Srgb => "ASTC 4x4 sRGB",
        ImportedFormat.Astc4x4 => "ASTC 4x4 linear",
        ImportedFormat.Astc5x5Srgb => "ASTC 5x5 sRGB",
        ImportedFormat.Astc5x5 => "ASTC 5x5 linear",
        ImportedFormat.Astc6x6Srgb => "ASTC 6x6 sRGB",
        ImportedFormat.Astc6x6 => "ASTC 6x6 linear",
        ImportedFormat.Astc8x8Srgb => "ASTC 8x8 sRGB",
        ImportedFormat.Astc8x8 => "ASTC 8x8 linear",
        ImportedFormat.Rgb9e5 => "RGB9E5 HDR",
        _ => Format.ToString(),
    };
}

/// <summary>Which of an imported texture's channels a preview shows.</summary>
public enum PreviewChannel : uint
{
    /// <summary>Its color, opaque.</summary>
    Rgb = 0,

    /// <summary>Its red, as gray.</summary>
    Red = 1,

    /// <summary>Its green, as gray.</summary>
    Green = 2,

    /// <summary>Its blue, as gray.</summary>
    Blue = 3,

    /// <summary>Its alpha, as gray.</summary>
    Alpha = 4,
}

/// <summary>A source image as it is, for the Sprite Editor to draw it and cut it in its own pixels.</summary>
/// <param name="Width">How wide what is drawn is.</param>
/// <param name="Height">How tall.</param>
/// <param name="SourceWidth">How wide the source is.</param>
/// <param name="SourceHeight">How tall.</param>
/// <param name="Pixels">Four bytes a pixel, a row at a time from the top, its alpha not multiplied in.</param>
public sealed record SourcePicture(uint Width, uint Height, uint SourceWidth, uint SourceHeight, byte[] Pixels);

/// <summary>One mipmap of an imported texture, as a preview shows it: four bytes a pixel, opaque.</summary>
/// <param name="Width">How wide.</param>
/// <param name="Height">How tall.</param>
/// <param name="Pixels">Four bytes a pixel, a row at a time from the top.</param>
public sealed record TexturePreview(uint Width, uint Height, byte[] Pixels);

/// <summary>
/// The engine's texture importer: an image file and its settings in, a KTX2 file out, with its
/// mipmaps and no larger than its Max Size; and a preview of what it made.
/// </summary>
/// <remarks>
/// <b>No world, and any thread.</b> An import is a function of two files, so the editor runs as
/// many at once as it has threads to spare, and tells the world of each as it lands
/// (<see cref="World.UseImported"/>). A game built from the project never imports anything.
/// </remarks>
public static unsafe class TextureImporter
{
    private static uint? _version;

    /// <summary>
    /// The extensions of an image the engine imports as a texture, as its texture importer decodes them:
    /// PNG, JPEG, BMP, TGA and WebP, which Bevy's own loader reads too, and a sky's HDR files, Radiance's
    /// <c>.hdr</c> and OpenEXR's <c>.exr</c>, which only an import reads; and a noise texture's settings,
    /// <c>.noise</c>, and a packed texture's channels, <c>.texture</c>, which only an import makes texels of.
    /// </summary>
    public static IReadOnlyList<string> Extensions { get; } = [".png", ".jpg", ".jpeg", ".bmp", ".tga", ".webp", ".hdr", ".exr", ".noise", ".texture"];

    /// <summary>Whether <paramref name="path"/> names an image the engine imports as a texture; see <see cref="Extensions"/>.</summary>
    public static bool IsImage(string path) =>
        Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What a pack names the light a cubemap's sky gives after the cubemap's own path: its diffuse cube,
    /// then its specular one, as <c>abyss_core::texture::LIGHT_SUFFIXES</c> reads them.
    /// </summary>
    public static IReadOnlyList<string> LightSuffixes { get; } = ["#diffuse", "#specular"];

    /// <summary>
    /// Where a cubemap's import keeps the light its sky gives, beside <paramref name="artifact"/>:
    /// <c>&lt;id&gt;.diffuse.ktx2</c>, then <c>&lt;id&gt;.specular.ktx2</c>, as the import writes them.
    /// </summary>
    public static IReadOnlyList<string> LightMapsOf(string artifact) =>
        [Path.ChangeExtension(artifact, ".diffuse.ktx2"), Path.ChangeExtension(artifact, ".specular.ktx2")];

    /// <summary>The importer's version: a texture imported by any other is imported again.</summary>
    public static uint Version
    {
        get
        {
            if (_version is { } known)
            {
                return known;
            }

            uint version;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_texture_importer_version(&version));
            _version = version;
            return version;
        }
    }

    /// <summary>Imports <paramref name="source"/> as <paramref name="settings"/> say, into <paramref name="artifact"/>.</summary>
    /// <param name="source">The image file, its whole path.</param>
    /// <param name="settings">How it is imported.</param>
    /// <param name="artifact">The KTX2 file to write, its whole path; written whole, its folder made.</param>
    /// <returns>What it made.</returns>
    /// <exception cref="AbyssException">The source cannot be read or decoded, or the artifact written; the message says which and why.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static ImportedTexture Import(string source, ImportSettings settings, string artifact) =>
        Import(source, settings, ImportTarget.Desktop, artifact);

    /// <summary>
    /// Imports <paramref name="source"/> as <paramref name="settings"/> say, for the GPUs
    /// <paramref name="target"/> names, into <paramref name="artifact"/>: a desktop's, as the editor
    /// draws with, or a phone's, in the ASTC its Compression or its Format picks.
    /// </summary>
    /// <param name="source">The image file, its whole path.</param>
    /// <param name="settings">How it is imported.</param>
    /// <param name="target">What it is imported for.</param>
    /// <param name="artifact">The KTX2 file to write, its whole path; written whole, its folder made.</param>
    /// <returns>What it made.</returns>
    /// <exception cref="AbyssException">The source cannot be read or decoded, or the artifact written; the message says which and why.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static ImportedTexture Import(string source, ImportSettings settings, ImportTarget target, string artifact)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        ImportedTexture made;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_texture_import(source, &settings, &target, artifact, &made));
        return made;
    }

    /// <summary>
    /// Imports a packed texture, its red, green, blue and alpha each read from a channel of an image or
    /// set to a number as <paramref name="channels"/> say, as <paramref name="settings"/> say, for the GPUs
    /// <paramref name="target"/> names, into <paramref name="artifact"/>. Its size is the largest of its
    /// images', a smaller one stretched to it; of numbers alone, four texels square.
    /// </summary>
    /// <param name="channels">Its four channels, red, green, blue and alpha, each image by its whole path.</param>
    /// <param name="name">Its own file, its whole path, named in what an error says.</param>
    /// <param name="settings">How it is imported.</param>
    /// <param name="target">What it is imported for.</param>
    /// <param name="artifact">The KTX2 file to write, its whole path; written whole, its folder made.</param>
    /// <returns>What it made.</returns>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is not four channels.</exception>
    /// <exception cref="AbyssException">An image cannot be read or decoded, a value is outside 0 to 1, or the artifact cannot be written; the message says which and why.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static ImportedTexture ImportPacked(IReadOnlyList<PackedChannel> channels, string name, ImportSettings settings, ImportTarget target, string artifact)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        ImportedTexture made;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_texture_import_packed(ChannelsJson(channels), name, &settings, &target, artifact, &made));
        return made;
    }

    /// <summary>
    /// The image a packed texture's <paramref name="channels"/> make, as <see cref="ImportPacked"/>
    /// imports it, given as <see cref="Source"/> gives an image file: no wider or taller than
    /// <paramref name="largest"/>, made smaller evenly where it is larger, with its own size.
    /// </summary>
    /// <param name="channels">Its four channels, red, green, blue and alpha, each image by its whole path.</param>
    /// <param name="name">Its own file, its whole path, named in what an error says.</param>
    /// <param name="largest">The widest and tallest the picture is.</param>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is not four channels.</exception>
    /// <exception cref="AbyssException">An image cannot be read or decoded, or a value is outside 0 to 1.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static SourcePicture SourcePacked(IReadOnlyList<PackedChannel> channels, string name, uint largest)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfZero(largest);

        string json = ChannelsJson(channels);
        var pixels = new byte[(long)largest * largest * 4];
        uint width;
        uint height;
        uint sourceWidth;
        uint sourceHeight;
        fixed (byte* buffer = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_texture_source_packed(json, name, largest, buffer, (uint)Math.Min(pixels.LongLength, uint.MaxValue), &width, &height, &sourceWidth, &sourceHeight));
        }

        return new SourcePicture(width, height, sourceWidth, sourceHeight, pixels[..(int)(width * height * 4)]);
    }

    /// <summary>A packed texture's four channels as the engine reads them: a JSON list, red first.</summary>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is not four channels.</exception>
    private static string ChannelsJson(IReadOnlyList<PackedChannel> channels)
    {
        if (channels.Count != 4)
        {
            throw new ArgumentException($"a packed texture has 4 channels, not {channels.Count}", nameof(channels));
        }

        using var stream = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (PackedChannel channel in channels)
            {
                writer.WriteStartObject();
                if (channel.File is { } file)
                {
                    writer.WriteString("file", file);
                }

                writer.WriteString("from", System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(channel.From.ToString()));
                writer.WriteBoolean("invert", channel.Invert);
                writer.WriteNumber("value", channel.Value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Mipmap <paramref name="level"/> of an imported texture, as <paramref name="channel"/>, no wider or taller than
    /// <paramref name="largest"/>: of a 3D texture, its slice <paramref name="slice"/>; of any other, slice 0 alone.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read or has no such level or slice.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static TexturePreview Preview(string artifact, uint level, uint slice, PreviewChannel channel, uint largest)
    {
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentOutOfRangeException.ThrowIfZero(largest);

        var pixels = new byte[largest * largest * 4];
        uint width;
        uint height;
        fixed (byte* buffer = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_texture_preview(artifact, level, slice, (uint)channel, largest, buffer, (uint)pixels.Length, &width, &height));
        }

        return new TexturePreview(width, height, pixels[..(int)(width * height * 4)]);
    }

    /// <summary>
    /// An imported 3D texture seen as a cube of smoke, <paramref name="largest"/> pixels square: from <paramref name="yaw"/>
    /// degrees round its up axis and <paramref name="pitch"/> degrees above it, its <paramref name="channel"/> how thick it
    /// is at each point, with the cube's edges.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read or is no 3D texture.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static TexturePreview PreviewVolume(string artifact, PreviewChannel channel, float yaw, float pitch, uint largest)
    {
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentOutOfRangeException.ThrowIfZero(largest);

        var pixels = new byte[largest * largest * 4];
        uint width;
        uint height;
        fixed (byte* buffer = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_texture_preview_volume(artifact, (uint)channel, yaw, pitch, largest, buffer, (uint)pixels.Length, &width, &height));
        }

        return new TexturePreview(width, height, pixels[..(int)(width * height * 4)]);
    }

    /// <summary>The image file <paramref name="source"/> as it is - not its import - no wider or taller than <paramref name="largest"/>, made smaller evenly where it is larger.</summary>
    /// <exception cref="AbyssException">The file cannot be read or decoded.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static SourcePicture Source(string source, uint largest)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentOutOfRangeException.ThrowIfZero(largest);

        var pixels = new byte[(long)largest * largest * 4];
        uint width;
        uint height;
        uint sourceWidth;
        uint sourceHeight;
        fixed (byte* buffer = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_texture_source(source, largest, buffer, (uint)Math.Min(pixels.LongLength, uint.MaxValue), &width, &height, &sourceWidth, &sourceHeight));
        }

        return new SourcePicture(width, height, sourceWidth, sourceHeight, pixels[..(int)(width * height * 4)]);
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Says the image at <paramref name="path"/> has been imported into <paramref name="artifact"/>
    /// with <paramref name="settings"/>: every load of the path reads the import, and an image
    /// already loaded from it is the import from now on, under the id it has, every material drawn
    /// with it drawing the import. A source still being read is waited for.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    /// <param name="artifact">The import, its whole path.</param>
    /// <param name="settings">The settings it was imported with, which say how it is sampled too.</param>
    /// <exception cref="AbyssException">The import cannot be read; the path goes on reading its source.</exception>
    public void UseImported(string path, string artifact, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_use_imported(_handle, path, artifact, &settings));
        }
    }

    /// <summary>
    /// Says how the project's image at <paramref name="path"/> is read, as its import settings say:
    /// every load of it from its source from now on reads it so, whoever asks for it - a sprite a
    /// scene names, a frame of a clip, a material file's slot - with its own filter and wrap and its
    /// colors read as it says. What a game played from its folders tells its world of each image
    /// before anything is loaded: an image read from its source already keeps how it was read.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    /// <param name="settings">Its import settings; <see cref="ImportSettings.NothingSaid"/> forgets what was said.</param>
    /// <exception cref="AbyssException">The path leaves the asset root, or the settings name what this build does not.</exception>
    public void UseImageSettings(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_use_settings(_handle, path, &settings));
        }
    }
}
