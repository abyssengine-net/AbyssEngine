using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Project panel's pictures of images: read in the background, a small image kept as it is to
/// be enlarged crisp, a large one made smaller by the average of what is under each pixel, a slice
/// cut from the image as it is, and read again for a new version of the file.
/// </summary>
public sealed class ProjectThumbnailsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-thumbnails-{Guid.NewGuid():N}");

    public ProjectThumbnailsTests() => Directory.CreateDirectory(_root);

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

    /// <summary>A TGA of <paramref name="width"/> by <paramref name="height"/>, each pixel the color <paramref name="color"/> gives it, as red, green, blue and alpha.</summary>
    private string Tga(string name, int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> color)
    {
        string path = Path.Combine(_root, name);
        var bytes = new List<byte>(18 + (width * height * 4));
        bytes.AddRange([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 32, 0x28]);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                (byte r, byte g, byte b, byte a) = color(x, y);
                bytes.AddRange([b, g, r, a]);
            }
        }

        File.WriteAllBytes(path, [.. bytes]);
        return path;
    }

    /// <summary>
    /// A small image is its picture as it is, exact; a large one is made smaller to fit, keeping its
    /// shape, each pixel the average of those under it weighed by their alpha, so a clear pixel beside
    /// a red one leaves it red and half as opaque, not darker.
    /// </summary>
    [Fact]
    public void ASmallImageIsKeptAndALargeOneMadeSmallerByItsAverage()
    {
        byte[] small = new byte[16 * 16 * 4];
        Assert.Equal((16, 16, small, true), ProjectThumbnails.Fit(small, 16, 16));

        // Red and clear pixels in turn, 512 by 4: made 128 by 1, each four of them, half of them red.
        byte[] striped = new byte[512 * 4 * 4];
        for (int at = 0; at < 512 * 4; at += 2)
        {
            striped[at * 4] = 255;
            striped[(at * 4) + 3] = 255;
        }

        (int width, int height, byte[] pixels, bool exact) = ProjectThumbnails.Fit(striped, 512, 4);
        Assert.Equal((128, 1, false), (width, height, exact));
        Assert.Equal([255, 0, 0, 128], pixels[..4]);
    }

    /// <summary>
    /// Pixel art drawn smaller than its own pixels, as a sheet's picture is in a row of an importer's
    /// Inspector, is drawn from a copy that small, each pixel the average of those under it: every
    /// one-pixel line of the sheet still shows, where its nearest pixels would leave some out. One
    /// that fits, or one already made smaller, is drawn as it is.
    /// </summary>
    [Fact]
    public void PixelArtDrawnSmallerKeepsEveryLine()
    {
        // 128 by 64, clear but for a white line down every eighth column.
        byte[] lined = new byte[128 * 64 * 4];
        for (int y = 0; y < 64; y++)
        {
            for (int x = 3; x < 128; x += 8)
            {
                lined.AsSpan(((y * 128) + x) * 4, 4).Fill(255);
            }
        }

        var sheet = new Thumbnail(128, 64, lined, Exact: true, Version: 7);
        Thumbnail shrunk = Assert.IsType<Thumbnail>(ProjectThumbnails.Shrunk(sheet, 48));
        Assert.Equal((48, 24, false, 7), (shrunk.Width, shrunk.Height, shrunk.Exact, shrunk.Version));
        int lit = Enumerable.Range(0, 48).Count(x => shrunk.Pixels[(((10 * 48) + x) * 4) + 3] > 0);
        Assert.Equal(16, lit);

        Assert.Null(ProjectThumbnails.Shrunk(sheet, 128));
        Assert.Null(ProjectThumbnails.Shrunk(sheet with { Exact = false }, 48));
    }

    /// <summary>
    /// A picture is read in the background: none at first, the image's once it is read; a slice's is
    /// its rectangle of the image as it is; a new version of the file is read again, the last picture
    /// shown meanwhile; and a file that is no image has none.
    /// </summary>
    [Fact]
    public void APictureIsReadInTheBackgroundAndASliceIsCutFromItsImage()
    {
        // A sheet of two frames, 200 by 50: the left one red, the right one blue.
        string sheet = Tga("sheet.tga", 200, 50, (x, _) => x < 100 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255));
        var thumbnails = new ProjectThumbnails();

        Assert.Null(thumbnails.Of("sheet", sheet, "1"));
        thumbnails.Finish();
        Thumbnail whole = Assert.IsType<Thumbnail>(thumbnails.Of("sheet", sheet, "1"));
        Assert.Equal((128, 32, false), (whole.Width, whole.Height, whole.Exact));

        Assert.Null(thumbnails.Of("sheet#blue", sheet, "1", (100, 0, 100, 50)));
        thumbnails.Finish();
        Thumbnail blue = Assert.IsType<Thumbnail>(thumbnails.Of("sheet#blue", sheet, "1", (100, 0, 100, 50)));
        Assert.Equal((100, 50, true), (blue.Width, blue.Height, blue.Exact));
        Assert.Equal([0, 0, 255, 255], blue.Pixels[..4]);

        // Drawn anew as a green square: the old picture until the new one is read.
        Tga("sheet.tga", 40, 40, (_, _) => (0, 255, 0, 255));
        Assert.Same(whole, thumbnails.Of("sheet", sheet, "2"));
        thumbnails.Finish();
        Thumbnail green = Assert.IsType<Thumbnail>(thumbnails.Of("sheet", sheet, "2"));
        Assert.Equal((40, 40, true), (green.Width, green.Height, green.Exact));
        Assert.NotEqual(whole.Version, green.Version);

        string text = Path.Combine(_root, "not.png");
        File.WriteAllText(text, "not an image");
        Assert.Null(thumbnails.Of("not", text, "1"));
        thumbnails.Finish();
        Assert.Null(thumbnails.Of("not", text, "1"));
    }

    /// <summary>A slice of an image read smaller than it is is cut from where it is in what was read.</summary>
    [Fact]
    public void ASliceOfAnImageReadSmallerIsCutWhereItIs()
    {
        var picture = new SourcePicture(4, 2, 8, 4, [.. Enumerable.Range(0, 4 * 2 * 4).Select(at => (byte)at)]);
        (int width, int height, byte[] pixels) = ProjectThumbnails.Cut(picture, (4, 2, 4, 2));
        Assert.Equal((2, 1), (width, height));
        Assert.Equal([.. Enumerable.Range((((1 * 4) + 2) * 4), 8).Select(at => (byte)at)], pixels);
    }
}
