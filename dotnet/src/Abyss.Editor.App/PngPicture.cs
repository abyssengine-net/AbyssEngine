using System.Buffers.Binary;
using System.IO.Compression;

namespace Abyss.Editor.App;

/// <summary>A picture read from a PNG file: its size and its pixels, red, green, blue and alpha, a byte each, row by row from the top.</summary>
/// <param name="Width">How many pixels across.</param>
/// <param name="Height">How many pixels down.</param>
/// <param name="Rgba">Four bytes a pixel, not premultiplied.</param>
internal sealed record PngPicture(int Width, int Height, byte[] Rgba)
{
    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Reads a PNG file of eight bits a channel, not interlaced, in color with alpha or without, or
    /// gray with alpha or without: what the editor's own pictures are, read before the engine that
    /// reads every other kind is loaded (see <see cref="Splash"/>). Null for anything else, or a file
    /// that is not whole.
    /// </summary>
    /// <remarks>
    /// As the PNG specification has it (W3C, Portable Network Graphics, Third Edition): the header's
    /// size and kind, the image data's chunks joined and inflated as zlib, and each row's filter —
    /// none, sub, up, average or Paeth — undone against the row above.
    /// </remarks>
    public static PngPicture? Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < Signature.Length || !file[..Signature.Length].SequenceEqual(Signature))
        {
            return null;
        }

        int width = 0;
        int height = 0;
        int channels = 0;
        using var packed = new MemoryStream();
        int at = Signature.Length;

        while (at + 8 <= file.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            ReadOnlySpan<byte> kind = file.Slice(at + 4, 4);
            if (length < 0 || at + 12 + length > file.Length)
            {
                return null;
            }

            ReadOnlySpan<byte> data = file.Slice(at + 8, length);
            if (kind.SequenceEqual("IHDR"u8))
            {
                if (length < 13)
                {
                    return null;
                }

                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                byte depth = data[8];
                byte color = data[9];
                byte interlace = data[12];
                channels = color switch
                {
                    0 => 1,
                    2 => 3,
                    4 => 2,
                    6 => 4,
                    _ => 0,
                };

                if (depth != 8 || channels == 0 || interlace != 0 || width <= 0 || height <= 0 || (long)width * height > 16_777_216)
                {
                    return null;
                }
            }
            else if (kind.SequenceEqual("IDAT"u8))
            {
                packed.Write(data);
            }
            else if (kind.SequenceEqual("IEND"u8))
            {
                break;
            }

            at += 12 + length;
        }

        if (channels == 0)
        {
            return null;
        }

        int stride = width * channels;
        byte[] rows = new byte[(stride + 1) * height];
        try
        {
            packed.Position = 0;
            using var inflating = new ZLibStream(packed, CompressionMode.Decompress);
            inflating.ReadExactly(rows);
        }
        catch (Exception broken) when (broken is InvalidDataException or EndOfStreamException)
        {
            return null;
        }

        byte[] rgba = new byte[width * height * 4];
        byte[] above = new byte[stride];
        byte[] row = new byte[stride];

        for (int y = 0; y < height; y++)
        {
            int start = y * (stride + 1);
            byte filter = rows[start];
            Array.Copy(rows, start + 1, row, 0, stride);
            if (!Unfilter(filter, row, above, channels))
            {
                return null;
            }

            for (int x = 0; x < width; x++)
            {
                int from = x * channels;
                int to = ((y * width) + x) * 4;
                (rgba[to], rgba[to + 1], rgba[to + 2], rgba[to + 3]) = channels switch
                {
                    1 => (row[from], row[from], row[from], (byte)255),
                    2 => (row[from], row[from], row[from], row[from + 1]),
                    3 => (row[from], row[from + 1], row[from + 2], (byte)255),
                    _ => (row[from], row[from + 1], row[from + 2], row[from + 3]),
                };
            }

            (above, row) = (row, above);
        }

        return new PngPicture(width, height, rgba);
    }

    /// <summary>Undoes one row's filter in place, against the row above it, which is all nought above the first; false for a filter that is none of the five.</summary>
    private static bool Unfilter(byte filter, byte[] row, byte[] above, int bytesPerPixel)
    {
        for (int i = 0; i < row.Length; i++)
        {
            int left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
            int up = above[i];
            int upLeft = i >= bytesPerPixel ? above[i - bytesPerPixel] : 0;

            int predicted = filter switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, upLeft),
                _ => -1,
            };

            if (predicted < 0)
            {
                return false;
            }

            row[i] = (byte)(row[i] + predicted);
        }

        return true;
    }

    /// <summary>The Paeth predictor: whichever of left, above and above-left is nearest left + above - above-left, in that order on a tie.</summary>
    private static int Paeth(int left, int up, int upLeft)
    {
        int estimate = left + up - upLeft;
        int toLeft = Math.Abs(estimate - left);
        int toUp = Math.Abs(estimate - up);
        int toUpLeft = Math.Abs(estimate - upLeft);
        return toLeft <= toUp && toLeft <= toUpLeft ? left : toUp <= toUpLeft ? up : upLeft;
    }
}
