using System.Buffers.Binary;
using System.Text;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Tooling.Tests;

/// <summary>
/// What a built game's Windows executable carries - its version information and its icon - written
/// as a compiled resource file the linker takes, and read back here as Windows reads it.
/// </summary>
public sealed class WindowsResourcesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-windows-resources-{Guid.NewGuid():N}");

    public WindowsResourcesTests() => Directory.CreateDirectory(_root);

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

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    private static string Logo(int size) => Path.Combine(Repository(), "assets", "icons", "logo", $"abyss_{size}.png");

    private static WindowsDetails Orbit(string company = "Abyss Samples") =>
        WindowsDetails.Of(
            new PlayerSettings { Company = company, Product = "Orbit", Version = "1.2.3" },
            "Orbit",
            2026);

    /// <summary>
    /// The details Player gives an executable: its own description and copyright where it has them,
    /// and the product's name and "© year company" where it does not; the file named after the executable.
    /// </summary>
    [Fact]
    public void TheDetailsFollowPlayer()
    {
        WindowsDetails details = Orbit();

        Assert.Equal(
            ("Abyss Samples", "Orbit", "Orbit", "© 2026 Abyss Samples", "1.2.3", "Orbit.exe"),
            (details.Company, details.Product, details.Description, details.Copyright, details.Version, details.FileName));
        Assert.Equal([1, 2, 3, 0], details.FileVersion);

        WindowsDetails unnamed = WindowsDetails.Of(new PlayerSettings { Description = "Moons", Copyright = "Mine" }, "Abyss.Orbit", 2026);
        Assert.Equal(("Abyss.Orbit", "Moons", "Mine", string.Empty), (unnamed.Product, unnamed.Description, unnamed.Copyright, unnamed.Company));
    }

    /// <summary>
    /// The file is the empty entry that says it is a 32-bit one, an icon image for each size - the
    /// PNG as it was given - the group naming them as resource 1, each with its size, and the version
    /// information; every entry on a four-byte boundary.
    /// </summary>
    [Fact]
    public void TheIconIsEverySizeAndAGroupNamingThem()
    {
        byte[] big = WindowsIcon.Png(Logo(256), 256);
        byte[] small = WindowsIcon.Png(Logo(16), 16);
        string path = Path.Combine(_root, "made", "game.res");

        WindowsResources.Write(path, Orbit(), [(256, big), (16, small)]);
        byte[] file = File.ReadAllBytes(path);
        List<Entry> entries = Entries(file);

        Assert.Equal(0, file.Length % 4);
        Assert.Equal(new Entry(0, 0, 0, []), entries[0] with { Data = [] });
        Assert.Empty(entries[0].Data);

        Assert.Equal([(3, 1), (3, 2), (14, 1), (16, 1)], entries.Skip(1).Select(entry => ((int)entry.Type, (int)entry.Name)));
        Assert.All(entries.Skip(1), entry => Assert.Equal(0x0409, entry.Language));
        Assert.Equal(big, entries[1].Data);
        Assert.Equal(small, entries[2].Data);

        byte[] group = entries[3].Data;
        Assert.Equal((0, 1, 2), (U16(group, 0), U16(group, 2), U16(group, 4)));
        Assert.Equal(6 + (14 * 2), group.Length);

        // 256 is written as nothing, as the format has it; each with its depth, its length and its number.
        Assert.Equal((0, 0, 1, 32, big.Length, 1), (group[6], group[7], U16(group, 10), U16(group, 12), (int)BinaryPrimitives.ReadUInt32LittleEndian(group.AsSpan(14)), U16(group, 18)));
        Assert.Equal((16, 16, 1, 32, small.Length, 2), (group[20], group[21], U16(group, 24), U16(group, 26), (int)BinaryPrimitives.ReadUInt32LittleEndian(group.AsSpan(28)), U16(group, 32)));
    }

    /// <summary>With no icon there is no icon: the empty entry and the version information alone.</summary>
    [Fact]
    public void WithNoIconThereIsOnlyTheVersion()
    {
        string path = Path.Combine(_root, "game.res");
        WindowsResources.Write(path, Orbit(), []);

        Assert.Equal([0, 16], Entries(File.ReadAllBytes(path)).Select(entry => (int)entry.Type));
    }

    /// <summary>
    /// The version information is what Explorer's Details tab shows: every string, in English and
    /// UTF-16 - a company in Cyrillic too - the translation saying so, and the fixed numbers, the
    /// file's version as four.
    /// </summary>
    [Fact]
    public void TheVersionIsWhatExplorerShows()
    {
        string path = Path.Combine(_root, "game.res");
        WindowsResources.Write(path, Orbit("Бездна"), []);
        Entry version = Entries(File.ReadAllBytes(path))[1];

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        var values = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Walk(version.Data, strings, values);

        Assert.Equal("Бездна", strings["CompanyName"]);
        Assert.Equal("Orbit", strings["FileDescription"]);
        Assert.Equal("1.2.3.0", strings["FileVersion"]);
        Assert.Equal("Orbit", strings["InternalName"]);
        Assert.Equal("© 2026 Бездна", strings["LegalCopyright"]);
        Assert.Equal("Orbit.exe", strings["OriginalFilename"]);
        Assert.Equal("Orbit", strings["ProductName"]);
        Assert.Equal("1.2.3", strings["ProductVersion"]);
        Assert.Equal([0x09, 0x04, 0xB0, 0x04], values["Translation"]);

        byte[] fixedInfo = values["VS_VERSION_INFO"];
        Assert.Equal(52, fixedInfo.Length);
        Assert.Equal(0xFEEF04BDu, BinaryPrimitives.ReadUInt32LittleEndian(fixedInfo));
        Assert.Equal((1u << 16) | 2u, BinaryPrimitives.ReadUInt32LittleEndian(fixedInfo.AsSpan(8)));
        Assert.Equal(3u << 16, BinaryPrimitives.ReadUInt32LittleEndian(fixedInfo.AsSpan(12)));
        Assert.Equal((1u << 16) | 2u, BinaryPrimitives.ReadUInt32LittleEndian(fixedInfo.AsSpan(16)));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(fixedInfo.AsSpan(36)));
    }

    /// <summary>
    /// An icon is made as the engine makes it: a PNG kept where it is the size asked for, and scaled
    /// to it otherwise; its pixels four bytes each; and what is not a PNG refused, saying which file.
    /// </summary>
    [Fact]
    public void AnIconIsMadeAtTheSizeAsked()
    {
        byte[] kept = WindowsIcon.Png(Logo(16), 16);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, kept[..4]);
        Assert.Equal((16, 16), (BinaryPrimitives.ReadInt32BigEndian(kept.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(kept.AsSpan(20))));

        byte[] scaled = WindowsIcon.Png(Logo(256), 24);
        Assert.Equal((24, 24), (BinaryPrimitives.ReadInt32BigEndian(scaled.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(scaled.AsSpan(20))));

        Assert.Equal(48 * 48 * 4, WindowsIcon.Pixels(Logo(256), 48).Length);

        string text = Path.Combine(_root, "notes.png");
        File.WriteAllText(text, "not an image");
        AbyssException refused = Assert.Throws<AbyssException>(() => WindowsIcon.Png(text, 32));
        Assert.Contains("notes.png", refused.Message, StringComparison.Ordinal);
        Assert.Throws<AbyssException>(() => WindowsIcon.Pixels(text, 32));
    }

    private sealed record Entry(ushort Type, ushort Name, ushort Language, byte[] Data);

    private static int U16(byte[] bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));

    /// <summary>The entries of a resource file, each header checked as it is read: its size, its type and number given as numbers.</summary>
    private static List<Entry> Entries(byte[] file)
    {
        var entries = new List<Entry>();
        int at = 0;
        while (at < file.Length)
        {
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
            Assert.Equal(32u, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at + 4)));
            Assert.Equal(0xFFFF, U16(file, at + 8));
            Assert.Equal(0xFFFF, U16(file, at + 12));
            entries.Add(new Entry((ushort)U16(file, at + 10), (ushort)U16(file, at + 14), (ushort)U16(file, at + 22), file[(at + 32)..(at + 32 + size)]));
            at = (at + 32 + size + 3) & ~3;
        }

        return entries;
    }

    /// <summary>A block of version information and those under it: each string's text by its key, and every other value's bytes.</summary>
    private static void Walk(ReadOnlySpan<byte> block, Dictionary<string, string> strings, Dictionary<string, byte[]> values)
    {
        int length = BinaryPrimitives.ReadUInt16LittleEndian(block);
        int valueLength = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
        int type = BinaryPrimitives.ReadUInt16LittleEndian(block[4..]);

        int at = 6;
        var key = new StringBuilder();
        for (char letter; (letter = (char)BinaryPrimitives.ReadUInt16LittleEndian(block[at..])) != 0; at += 2)
        {
            key.Append(letter);
        }

        at = (at + 2 + 3) & ~3;
        if (valueLength > 0)
        {
            if (type == 1)
            {
                strings[key.ToString()] = Encoding.Unicode.GetString(block.Slice(at, (valueLength - 1) * 2));
                at += valueLength * 2;
            }
            else
            {
                values[key.ToString()] = block.Slice(at, valueLength).ToArray();
                at += valueLength;
            }
        }

        at = (at + 3) & ~3;
        while (at < length)
        {
            int child = BinaryPrimitives.ReadUInt16LittleEndian(block[at..]);
            Walk(block.Slice(at, child), strings, values);
            at = (at + child + 3) & ~3;
        }
    }
}
