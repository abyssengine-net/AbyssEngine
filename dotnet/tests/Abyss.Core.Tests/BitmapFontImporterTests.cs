using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Abyss.BitmapFonts;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// The engine's Bitmap Fonts package's importer of BMFont's text format: each page read beside the
/// file at its own size, each letter where it says, standing on the line its <c>base</c> says, its
/// kerning kept; white letters tinted and colored ones not, unless its settings say; a letter on a
/// page the file does not name left out and said; the binary and XML formats refused.
/// </summary>
public sealed class BitmapFontImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-bitmap-fonts-{Guid.NewGuid():N}");

    public BitmapFontImporterTests()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, "letters_0.png"), Page(16, 8, (x, _) => x < 8 ? [255, 255, 255, 230] : [255, 255, 255, 104]));
        File.WriteAllBytes(Path.Combine(_root, "icon_1.png"), Page(8, 8, (_, _) => [200, 30, 30, 255]));
    }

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

    /// <summary>The header says pages of 256 pixels, as a hand-written exporter does; each is read at its own size.</summary>
    private const string Font = """
        info face="Little Titans" size=-16 bold=0 italic=0 charset="" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
        common lineHeight=16 base=12 scaleW=256 scaleH=256 pages=2 packed=0 alphaChnl=1 redChnl=0 greenChnl=0 blueChnl=0
        page id=0 file="letters_0.png"
        page id=1 file="icon_1.png"
        chars count=5
        char id=65 x=0 y=0 width=8 height=8 xoffset=1 yoffset=2 xadvance=9 page=0 chnl=15
        char id=66 x=8 y=0 width=8 height=8 xoffset=0 yoffset=2 xadvance=9 page=0 chnl=15
        char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0 xadvance=5 page=0 chnl=15
        char id=177 x=0 y=0 width=8 height=8 xoffset=0 yoffset=0 xadvance=8 page=1 chnl=15
        char id=67 x=0 y=0 width=8 height=8 xoffset=0 yoffset=0 xadvance=8 page=7 chnl=15
        kernings count=1
        kerning first=65 second=66 amount=-1
        """;

    /// <summary>
    /// A font of its letters, named by its face, at the size the file says, whose white letters are
    /// tinted and whose red icon keeps its color; a letter on a page it does not name is said.
    /// </summary>
    [Fact]
    public void ABitmapFontIsImportedIntoAFont()
    {
        string file = Path.Combine(_root, "little.fnt");
        File.WriteAllText(file, Font.ReplaceLineEndings("\r\n"));
        FileImportLanded landed = Imported(file, new BitmapFontSettings());

        Assert.Null(landed.Problem);
        Assert.Equal([Path.Combine(_root, "letters_0.png"), Path.Combine(_root, "icon_1.png")], landed.Reads);
        Assert.Equal(["letter 67 is on page 7, which the file does not name, so it is left out"], landed.Warnings);
        byte[] font = File.ReadAllBytes(Assert.Single(landed.Outputs).Artifact);
        Assert.Equal("Little Titans", Name(font));
        Assert.Equal(16, UnitsPerEm(font));

        // Glyphs 1 to 3 are the pictured A, B and the icon, by character; 4 is the space.
        Assert.Equal([1, 2], Tinted(font));
        Assert.Equal([1, 2, 3, 4], Tinted(File.ReadAllBytes(Imported(file, new BitmapFontSettings { Tint = LetterTint.All }).Outputs[0].Artifact)));
        Assert.Empty(Tinted(File.ReadAllBytes(Imported(file, new BitmapFontSettings { Tint = LetterTint.None }).Outputs[0].Artifact)));
        Assert.True(HasTable(font, "kern"));
    }

    /// <summary>A file of BMFont's binary or XML format says it is one, and makes nothing.</summary>
    [Fact]
    public void OtherFormatsAreRefused()
    {
        string binary = Path.Combine(_root, "binary.fnt");
        File.WriteAllBytes(binary, [(byte)'B', (byte)'M', (byte)'F', 3]);
        Assert.Contains("text format", Imported(binary, new BitmapFontSettings()).Problem, StringComparison.Ordinal);

        string xml = Path.Combine(_root, "xml.fnt");
        File.WriteAllText(xml, "<?xml version=\"1.0\"?>\n<font></font>");
        Assert.Contains("text format", Imported(xml, new BitmapFontSettings()).Problem, StringComparison.Ordinal);
    }

    /// <summary>Imports a file with the package's importer and <paramref name="settings"/>, and waits for what it came to.</summary>
    private FileImportLanded Imported(string file, BitmapFontSettings settings)
    {
        using World world = World.Create();
        BitmapFontSettings.Register(world);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<BitmapFontImporter>();
        Assert.Equal((".fnt", "Bitmap Font"), (world.Importers()[0].Extension, world.Importers()[0].Title));

        FileImportLanded? landed = null;
        using var done = new ManualResetEventSlim();
        byte[] bytes = MemoryMarshal.AsBytes(new Span<BitmapFontSettings>(ref settings)).ToArray();
        string stem = Path.GetFileNameWithoutExtension(file) + settings.Tint;
        world.ImportFile(new FileImportJob(typeof(BitmapFontImporter).FullName!, Path.GetFileName(file), file, bytes, Path.Combine(_root, "made"), stem), made =>
        {
            landed = made;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "imported");
        return landed!;
    }

    /// <summary>Where a font's table is, or -1.</summary>
    private static int TableAt(byte[] font, string tag)
    {
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int at = 0; at < tables; at++)
        {
            int record = 12 + (16 * at);
            if (font.AsSpan(record, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(tag)))
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        return -1;
    }

    private static bool HasTable(byte[] font, string tag) => TableAt(font, tag) >= 0;

    /// <summary>The glyphs a font's table of the engine's lists as tinted.</summary>
    private static int[] Tinted(byte[] font)
    {
        int start = TableAt(font, "ABTL");
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 2));
        return [.. Enumerable.Range(0, count).Select(index => (int)BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 4 + (2 * index))))];
    }

    private static int UnitsPerEm(byte[] font) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(TableAt(font, "head") + 18));

    /// <summary>A font's family, its first name record, UTF-16.</summary>
    private static string Name(byte[] font)
    {
        int at = TableAt(font, "name");
        int strings = at + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 4));
        int length = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 6 + 8));
        int offset = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at + 6 + 10));
        return System.Text.Encoding.BigEndianUnicode.GetString(font, strings + offset, length);
    }

    /// <summary>A page of <paramref name="width"/> x <paramref name="height"/>, each pixel as <paramref name="pixel"/> says.</summary>
    private static byte[] Page(int width, int height, Func<int, int, byte[]> pixel)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < width; x++)
            {
                raw.Write(pixel(x, y));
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
}
