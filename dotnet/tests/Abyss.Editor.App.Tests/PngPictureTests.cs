using System.Buffers.Binary;
using System.IO.Compression;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The splash's logo is read before the engine is loaded, by a reader of PNG files of its own: eight
/// bits a channel, not interlaced, in color or gray, with alpha or without, each row's filter undone.
/// </summary>
public sealed class PngPictureTests
{
    /// <summary>The editor's own logo reads as it is: its corners clear, its eye's middle an opaque violet.</summary>
    [Fact]
    public void TheEditorsLogoReads()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "assets", "icons", "logo", "abyss_128.png");
        PngPicture logo = Assert.IsType<PngPicture>(PngPicture.Read(File.ReadAllBytes(file)));

        Assert.Equal((128, 128, 128 * 128 * 4), (logo.Width, logo.Height, logo.Rgba.Length));
        Assert.Equal(0, logo.Rgba[3]);
        int middle = ((64 * 128) + 64) * 4;
        Assert.Equal(255, logo.Rgba[middle + 3]);
        Assert.True(logo.Rgba[middle + 2] > logo.Rgba[middle] + 20, $"blue {logo.Rgba[middle + 2]} over red {logo.Rgba[middle]}");
    }

    /// <summary>
    /// Pixels written with each of the five filters, a row each, read back as they were: in color with
    /// alpha and without, and gray with alpha and without.
    /// </summary>
    [Theory]
    [InlineData(6, 4)]
    [InlineData(2, 3)]
    [InlineData(4, 2)]
    [InlineData(0, 1)]
    public void EachFilterAndKindReadsBack(byte color, int channels)
    {
        const int Width = 7;
        const int Height = 5;
        var random = new Random(color);
        byte[] pixels = new byte[Width * Height * channels];
        random.NextBytes(pixels);

        PngPicture read = Assert.IsType<PngPicture>(PngPicture.Read(Png(Width, Height, color, channels, pixels, row => (byte)row)));

        for (int i = 0; i < Width * Height; i++)
        {
            byte[] expected = channels switch
            {
                4 => pixels[(i * 4)..((i * 4) + 4)],
                3 => [pixels[i * 3], pixels[(i * 3) + 1], pixels[(i * 3) + 2], 255],
                2 => [pixels[i * 2], pixels[i * 2], pixels[i * 2], pixels[(i * 2) + 1]],
                _ => [pixels[i], pixels[i], pixels[i], 255],
            };
            Assert.Equal(expected, read.Rgba[(i * 4)..((i * 4) + 4)]);
        }
    }

    /// <summary>What it does not read is none: sixteen bits a channel, interlaced, a palette, an unknown filter, a file cut short, even by a chunk's check alone, or no PNG at all.</summary>
    [Fact]
    public void WhatItDoesNotReadIsNone()
    {
        byte[] pixels = new byte[2 * 2 * 4];
        Assert.NotNull(PngPicture.Read(Png(2, 2, 6, 4, pixels, _ => 0)));

        Assert.Null(PngPicture.Read(Png(2, 2, 6, 4, pixels, _ => 0, depth: 16)));
        Assert.Null(PngPicture.Read(Png(2, 2, 6, 4, pixels, _ => 0, interlace: 1)));
        Assert.Null(PngPicture.Read(Png(2, 2, 3, 1, new byte[4], _ => 0)));
        Assert.Null(PngPicture.Read(Png(2, 2, 6, 4, pixels, _ => 5)));

        byte[] whole = Png(2, 2, 6, 4, pixels, _ => 0);
        Assert.Null(PngPicture.Read(whole[..^20]));

        // Cut short by its end and the last chunk's check alone, its data whole.
        Assert.Null(PngPicture.Read(whole[..^16]));
        Assert.Null(PngPicture.Read("not a picture"u8));
    }

    /// <summary>A PNG file of these pixels, each row written with the filter <paramref name="filterOf"/> gives it.</summary>
    private static byte[] Png(int width, int height, byte color, int channels, byte[] pixels, Func<int, byte> filterOf, byte depth = 8, byte interlace = 0)
    {
        int stride = width * channels;
        using var raw = new MemoryStream();
        byte[] above = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            byte filter = filterOf(y);
            byte[] row = pixels[(y * stride)..((y + 1) * stride)];
            raw.WriteByte(filter);
            for (int i = 0; i < stride; i++)
            {
                int left = i >= channels ? row[i - channels] : 0;
                int up = above[i];
                int upLeft = i >= channels ? above[i - channels] : 0;
                int predicted = filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => 0,
                };
                raw.WriteByte((byte)(row[i] - predicted));
            }

            above = row;
        }

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(zlib);
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = depth;
        header[9] = color;
        header[12] = interlace;

        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR"u8, header);

        // Its data in two chunks, which are read as one.
        byte[] data = packed.ToArray();
        Chunk(file, "IDAT"u8, data[..(data.Length / 2)]);
        Chunk(file, "IDAT"u8, data[(data.Length / 2)..]);
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static void Chunk(Stream file, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(kind);
        file.Write(data);

        // The chunk's check, which the reader does not ask about.
        file.Write([0, 0, 0, 0]);
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        int estimate = left + up - upLeft;
        int toLeft = Math.Abs(estimate - left);
        int toUp = Math.Abs(estimate - up);
        int toUpLeft = Math.Abs(estimate - upLeft);
        return toLeft <= toUp && toLeft <= toUpLeft ? left : toUp <= toUpLeft ? up : upLeft;
    }
}
