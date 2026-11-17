namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A sprite sheet written for a test: an uncompressed TGA, which the engine reads as it reads any source image.</summary>
internal static class SheetImage
{
    /// <summary>
    /// A sheet 128 by 64: a 20-pixel square in the middle of each 32-pixel cell of its top row, two
    /// in its bottom row's first two cells, and its other two cells clear.
    /// </summary>
    public static void WriteCoins(string path) =>
        Write(path, 128, 64, (x, y) => (y < 32 ? x % 32 is >= 6 and < 26 && y % 32 is >= 6 and < 26 : x < 64 && x % 32 is >= 6 and < 26 && y % 32 is >= 6 and < 26)
            ? [230, 180, 60, 255]
            : [0, 0, 0, 0]);

    /// <summary>Writes a TGA of <paramref name="width"/> by <paramref name="height"/>, each pixel's red, green, blue and alpha from <paramref name="pixel"/>, its rows from the top.</summary>
    public static void Write(string path, int width, int height, Func<int, int, byte[]> pixel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        Span<byte> header = stackalloc byte[18];
        header[2] = 2;
        BitConverter.TryWriteBytes(header[12..], (ushort)width);
        BitConverter.TryWriteBytes(header[14..], (ushort)height);
        header[16] = 32;
        header[17] = 0x28;
        stream.Write(header);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte[] rgba = pixel(x, y);
                stream.Write([rgba[2], rgba[1], rgba[0], rgba[3]]);
            }
        }
    }
}
