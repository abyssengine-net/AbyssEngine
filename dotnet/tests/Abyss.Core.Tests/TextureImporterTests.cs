using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The engine's texture importer from C#: what it made crosses as the engine lays it out, a
/// preview of it, a world reading it in place of its source, and what cannot be imported refused.
/// </summary>
public sealed class TextureImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-texture-importer-{Guid.NewGuid():N}");

    public TextureImporterTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "textures"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Source);
    }

    private string Source => Path.Combine(_root, "assets", "textures", "checker.png");

    private string Artifact => Path.Combine(_root, "cache", "checker.ktx2");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>What an import made is the forty bytes the engine writes.</summary>
    [Fact]
    public void AnImportedTextureIsTheSizeTheAbiNames()
    {
        Assert.Equal(40, Marshal.SizeOf<ImportedTexture>());
        Assert.True(TextureImporter.Version >= 1);
    }

    /// <summary>
    /// A texture imported at a Max Size, its mipmaps down to one texel; a preview of one mipmap's
    /// red; and a world reading the import at once in place of its source.
    /// </summary>
    [Fact]
    public void ATextureIsImportedPreviewedAndRead()
    {
        ImportedTexture made = TextureImporter.Import(Source, new ImportSettings(default, default, default, default, MaxSize: 32), Artifact);

        Assert.Equal(new ImportedTexture(32, 32, 6, ImportedFormat.Bc1Srgb, 696, 64, 64), made);
        Assert.Equal("BC1 sRGB", made.FormatName);

        TexturePreview preview = TextureImporter.Preview(Artifact, 1, 0, PreviewChannel.Red, 8);
        Assert.Equal((8u, 8u, 8 * 8 * 4), (preview.Width, preview.Height, preview.Pixels.Length));
        Assert.All(preview.Pixels.Chunk(4), pixel => Assert.Equal(pixel[0], pixel[1]));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        world.UseImported("textures/checker.png", Artifact, ImportSettings.NothingSaid);
        ImageId image = world.LoadImage("textures/checker.png");
        Assert.Equal(AssetState.Loaded, world.StateOf(image));
    }

    /// <summary>
    /// An image imported as a 3D texture is cut into the slices its grid holds, stacked as deep as they
    /// are many, one level, as the image holds them; previewed a slice at a time, and refused a slice
    /// past its depth; and seen whole as a cube, which a flat import has none of.
    /// </summary>
    [Fact]
    public void AGridIsImportedAsA3DTexture()
    {
        var volume = new ImportSettings(default, default, default, default, Shape: ImportShape.Volume, Columns: 4, Rows: 2);
        ImportedTexture made = TextureImporter.Import(Source, volume, Artifact);

        Assert.Equal(new ImportedTexture(16, 32, 1, ImportedFormat.Rgba8Srgb, 16 * 32 * 8 * 4, 64, 64, 8), made);
        Assert.Equal((16u, 32u), (TextureImporter.Preview(Artifact, 0, 7, PreviewChannel.Rgb, 32).Width, TextureImporter.Preview(Artifact, 0, 7, PreviewChannel.Rgb, 32).Height));
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => TextureImporter.Preview(Artifact, 0, 8, PreviewChannel.Rgb, 64)).Status);

        TexturePreview cube = TextureImporter.PreviewVolume(Artifact, PreviewChannel.Rgb, 35f, 25f, 48);
        Assert.Equal((48u, 48u, 48 * 48 * 4), (cube.Width, cube.Height, cube.Pixels.Length));
        TextureImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => TextureImporter.PreviewVolume(Artifact, PreviewChannel.Rgb, 0f, 0f, 48)).Status);
    }

    /// <summary>A single channel is imported as its red alone, a byte a texel, and named so.</summary>
    [Fact]
    public void ASingleChannelIsAByteATexel()
    {
        var single = new ImportSettings(default, default, default, default, TextureType: ImportTextureType.SingleChannel, Compression: ImportCompression.Uncompressed);
        ImportedTexture made = TextureImporter.Import(Source, single, Artifact);

        Assert.Equal(ImportedFormat.R8, made.Format);
        Assert.Equal("R8 linear", made.FormatName);
        Assert.Equal(5461ul, made.Bytes);
        Assert.Equal((64u, 64u), (TextureImporter.Preview(Artifact, 0, 0, PreviewChannel.Rgb, 64).Width, TextureImporter.Preview(Artifact, 6, 0, PreviewChannel.Rgb, 64).Width));
    }

    /// <summary>
    /// Compressed, each type takes its format, named so: a single channel BC4, a normal map BC5,
    /// color at high quality BC7; and a texture's every level is whole blocks.
    /// </summary>
    [Fact]
    public void ATexturesTypeAndCompressionChooseItsFormat()
    {
        ImportedTexture Made(ImportTextureType type, ImportCompression compression) =>
            TextureImporter.Import(Source, new ImportSettings(default, default, default, default, TextureType: type, Compression: compression), Artifact);

        ImportedTexture single = Made(ImportTextureType.SingleChannel, ImportCompression.Default);
        Assert.Equal((ImportedFormat.Bc4, "BC4 linear"), (single.Format, single.FormatName));
        Assert.Equal(2744ul, single.Bytes);

        ImportedTexture normal = Made(ImportTextureType.NormalMap, ImportCompression.HighQuality);
        Assert.Equal((ImportedFormat.Bc5, "BC5 linear"), (normal.Format, normal.FormatName));

        ImportedTexture high = Made(ImportTextureType.Default, ImportCompression.HighQuality);
        Assert.Equal((ImportedFormat.Bc7Srgb, "BC7 sRGB"), (high.Format, high.FormatName));
        Assert.Equal(single.Bytes * 2, high.Bytes);

        ImportedTexture low = Made(ImportTextureType.Sprite, ImportCompression.LowQuality);
        Assert.Equal(ImportedFormat.Bc1Srgb, low.Format);
    }

    /// <summary>What cannot be imported, previewed or read is refused, saying which file.</summary>
    [Fact]
    public void WhatCannotBeImportedIsRefused()
    {
        AbyssException missing = Assert.Throws<AbyssException>(() => TextureImporter.Import(Path.Combine(_root, "none.png"), ImportSettings.NothingSaid, Artifact));
        Assert.Contains("none.png", missing.Message, StringComparison.Ordinal);
        Assert.Throws<AbyssException>(() => TextureImporter.Import(Source, new ImportSettings(default, default, default, default, MaxSize: 100), Artifact));
        Assert.Throws<AbyssException>(() => TextureImporter.Preview(Artifact, 0, 0, PreviewChannel.Rgb, 16));

        TextureImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        Assert.Throws<AbyssException>(() => TextureImporter.Preview(Artifact, 9, 0, PreviewChannel.Rgb, 16));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        world.LoadImage("textures/checker.png");
        Assert.Throws<AbyssException>(() => world.UseImported("textures/checker.png", Path.Combine(_root, "cache", "none.ktx2"), ImportSettings.NothingSaid));
    }

    /// <summary>
    /// An image twice as wide as it is tall imported as a Cubemap is six faces a quarter of its width
    /// across, RGB9E5 with their mipmaps, named so; its preview is a cross four faces wide and three
    /// tall; an image of no cubemap's shape is refused, saying its size. HDR files are images.
    /// </summary>
    [Fact]
    public void APanoramaIsImportedAsACubemapsSixFaces()
    {
        string sky = Path.Combine(_root, "assets", "textures", "sky.png");
        File.WriteAllBytes(sky, Png(64, 32));
        ImportSettings cube = ImportSettings.NothingSaid with { TextureType = ImportTextureType.Cubemap };
        string artifact = Path.Combine(_root, "cache", "sky.ktx2");

        ImportedTexture made = TextureImporter.Import(sky, cube, artifact);
        Assert.Equal(new ImportedTexture(16, 16, 5, ImportedFormat.Rgb9e5, 6 * 4 * (256 + 64 + 16 + 4 + 1), 64, 32), made);
        Assert.Equal("RGB9E5 HDR", made.FormatName);

        TexturePreview preview = TextureImporter.Preview(artifact, 0, 0, PreviewChannel.Rgb, 64);
        Assert.Equal((64u, 48u), (preview.Width, preview.Height));

        AbyssException refused = Assert.Throws<AbyssException>(() => TextureImporter.Import(Source, cube, Artifact));
        Assert.Contains("64 by 64", refused.Message, StringComparison.Ordinal);

        Assert.True(TextureImporter.IsImage("skies/day.hdr"));
        Assert.True(TextureImporter.IsImage("skies/night.EXR"));
    }

    /// <summary>
    /// A packed texture is imported from its channels: each the channel of an image it names, turned
    /// over where it says, or its number, as numbers as they are stored; not four channels, or an image
    /// that is not there, refused, naming it; and its file alone is no image.
    /// </summary>
    [Fact]
    public void APackedTextureIsImportedFromItsChannels()
    {
        string sky = Path.Combine(_root, "assets", "textures", "sky.png");
        File.WriteAllBytes(sky, Png(8, 8));
        string name = Path.Combine(_root, "assets", "textures", "mask.texture");
        File.WriteAllText(name, "{}");
        var numbers = new ImportSettings(default, ImportColor.Linear, default, default, Compression: ImportCompression.Uncompressed);
        PackedChannel[] channels =
        [
            new(sky, PackedChannelSource.Blue, false, 1f),
            new(sky, PackedChannelSource.Red, true, 1f),
            new(null, PackedChannelSource.Gray, false, 0.25f),
            new(sky, PackedChannelSource.Alpha, false, 1f),
        ];

        ImportedTexture made = TextureImporter.ImportPacked(channels, name, numbers, ImportTarget.Desktop, Artifact);
        Assert.Equal((8u, 8u, 4u, ImportedFormat.Rgba8), (made.Width, made.Height, made.Levels, made.Format));
        byte Shown(PreviewChannel channel) => TextureImporter.Preview(Artifact, 0, 0, channel, 8).Pixels[0];
        Assert.Equal(((byte)220, (byte)(255 - 90), (byte)64, (byte)255), (Shown(PreviewChannel.Red), Shown(PreviewChannel.Green), Shown(PreviewChannel.Blue), Shown(PreviewChannel.Alpha)));

        Assert.Throws<ArgumentException>(() => TextureImporter.ImportPacked(channels[..3], name, numbers, ImportTarget.Desktop, Artifact));
        string gone = Path.Combine(_root, "gone.png");
        AbyssException missing = Assert.Throws<AbyssException>(() => TextureImporter.ImportPacked([channels[0] with { File = gone }, .. channels[1..]], name, numbers, ImportTarget.Desktop, Artifact));
        Assert.Equal(AbyssStatus.InvalidImage, missing.Status);
        Assert.Contains("gone.png", missing.Message, StringComparison.Ordinal);
        Assert.Contains("mask.texture", Assert.Throws<AbyssException>(() => TextureImporter.Import(name, numbers, Artifact)).Message, StringComparison.Ordinal);
        Assert.True(TextureImporter.IsImage("textures/Road_MR.texture"));
    }

    /// <summary>A PNG <paramref name="width"/> by <paramref name="height"/>, sky blue.</summary>
    private static byte[] Png(int width, int height)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < width; x++)
            {
                raw.Write([90, 140, 220, 255]);
            }
        }

        using var packed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        png.Write(typed);
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in typed)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(length, crc ^ 0xFFFFFFFFu);
        png.Write(length);
    }
    /// <summary>
    /// A JPEG, a BMP and a TGA are imported as a PNG is, and read by a world in its source's place:
    /// their size, and their green, a JPEG's within what its compression loses.
    /// </summary>
    [Theory]
    [InlineData("green.jpg", 4)]
    [InlineData("green.JPEG", 4)]
    [InlineData("green.bmp", 1)]
    [InlineData("green.tga", 1)]
    public void AJpegABmpAndATgaAreImported(string name, int within)
    {
        string source = Path.Combine(_root, "assets", "textures", name);
        File.WriteAllBytes(source, Green(name));
        string artifact = Path.Combine(_root, "cache", name + ".ktx2");

        var uncompressed = new ImportSettings(default, default, default, default, Compression: ImportCompression.Uncompressed);
        ImportedTexture made = TextureImporter.Import(source, uncompressed, artifact);
        Assert.Equal((16u, 8u), (made.Width, made.Height));

        byte[] texel = TextureImporter.Preview(artifact, 0, 0, PreviewChannel.Rgb, 16).Pixels[..4];
        Assert.InRange(texel[0], 30 - within, 30 + within);
        Assert.InRange(texel[1], 160 - within, 160 + within);
        Assert.InRange(texel[2], 90 - within, 90 + within);
        Assert.Equal(255, texel[3]);

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        world.UseImported($"textures/{name}", artifact, uncompressed);
        Assert.Equal(AssetState.Loaded, world.StateOf(world.LoadImage($"textures/{name}")));
    }

    /// <summary>A green image 16 by 8 in the format <paramref name="name"/>'s extension names.</summary>
    private static byte[] Green(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => Convert.FromBase64String(GreenJpeg),
        ".bmp" => Bmp(16, 8, 30, 160, 90),
        _ => Tga(16, 8, 30, 160, 90),
    };

    /// <summary>A JPEG 16 by 8 of one green, (30, 160, 90), as Windows' own encoder wrote it.</summary>
    private const string GreenJpeg = "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAAIABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwChRRRXGfFn/9k=";

    /// <summary>A BMP of one color, 24 bits a pixel, its rows bottom up and padded to four bytes.</summary>
    private static byte[] Bmp(int width, int height, byte red, byte green, byte blue)
    {
        int row = ((width * 3) + 3) & ~3;
        byte[] bytes = new byte[54 + (row * height)];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(34), row * height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = 54 + (y * row) + (x * 3);
                (bytes[at], bytes[at + 1], bytes[at + 2]) = (blue, green, red);
            }
        }

        return bytes;
    }

    /// <summary>A TGA of one opaque color: uncompressed true color, 32 bits a pixel, top row first.</summary>
    private static byte[] Tga(int width, int height, byte red, byte green, byte blue)
    {
        byte[] bytes = new byte[18 + (width * height * 4)];
        bytes[2] = 2;
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(12), (short)width);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(14), (short)height);
        bytes[16] = 32;
        bytes[17] = 0x28;
        for (int at = 18; at < bytes.Length; at += 4)
        {
            (bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]) = (blue, green, red, 255);
        }

        return bytes;
    }
}
