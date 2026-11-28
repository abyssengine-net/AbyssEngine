using System.Buffers.Binary;
using System.Text;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// On Linux, every native library the editor carries - the engine's, Dear ImGui's, its packages',
/// the file dialog's - loads with glibc 2.34 and GCC 11's C++ library and runtime, RHEL 9's, whatever
/// glibc and GCC built them: a library asks for each call at the version the glibc or libstdc++ it was
/// built with has, and a newer one gives some calls newer versions
/// (rust/crates/abyss-core/native/glibc_floor.h).
/// </summary>
public sealed class LinuxLibrariesTests
{
    /// <summary>The newest version of each library's calls the editor's libraries may ask for, by the versions' prefix.</summary>
    private static readonly Dictionary<string, Version> Newest = new(StringComparer.Ordinal)
    {
        ["GLIBC"] = new Version(2, 34),
        ["GLIBCXX"] = new Version(3, 4, 29),
        ["CXXABI"] = new Version(1, 3, 13),
        ["GCC"] = new Version(11, 0),
    };

    /// <summary>
    /// Every version of a call any library of the editor's needs is one glibc 2.34 or GCC 11 has; a
    /// weak call, which a library loads without and looks for at run time, is not one it needs.
    /// </summary>
    [Fact]
    public void EveryLibraryLoadsWithGlibc234AndGcc11()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        List<string> read = [];
        List<string> newer = [];
        foreach (string library in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.so", SearchOption.AllDirectories))
        {
            IReadOnlyList<(string File, string Version, bool Weak)> needs = Elf.VersionsNeeded(File.ReadAllBytes(library));

            // A library for glibc, not Android's, which a package carries too.
            if (!needs.Any(need => need.File == "libc.so.6"))
            {
                continue;
            }

            read.Add(Path.GetFileName(library));
            foreach ((string file, string version, bool weak) in needs.Where(need => !need.Weak))
            {
                int split = version.LastIndexOf('_');
                if (split > 0
                    && Newest.TryGetValue(version[..split], out Version? newest)
                    && Version.TryParse(version[(split + 1)..], out Version? asked)
                    && asked > newest)
                {
                    newer.Add($"{Path.GetRelativePath(AppContext.BaseDirectory, library)} asks {file} for {version}");
                }
            }
        }

        Assert.Contains("libabyss_ffi.so", read);
        Assert.Contains("libcimgui.so", read);
        Assert.Contains("libjolt.so", read);
        Assert.Contains("librecast.so", read);
        Assert.Empty(newer);
    }

    /// <summary>What a 64-bit, little-endian ELF library says of the versions of other libraries' calls it needs, its GNU version needs.</summary>
    private static class Elf
    {
        private const uint VersionNeeds = 0x6ffffffe;
        private const ushort Weak = 0x2;

        /// <summary>Each version needed: the library it is of, its name (<c>GLIBC_2.34</c>), and whether only weak calls need it.</summary>
        public static IReadOnlyList<(string File, string Version, bool Weak)> VersionsNeeded(byte[] elf)
        {
            if (elf.Length < 64 || elf[0] != 0x7f || elf[1] != (byte)'E' || elf[2] != (byte)'L' || elf[3] != (byte)'F' || elf[4] != 2 || elf[5] != 1)
            {
                return [];
            }

            ReadOnlySpan<byte> bytes = elf;
            long sections = (long)BinaryPrimitives.ReadUInt64LittleEndian(bytes[0x28..]);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x3A..]);
            int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x3C..]);
            List<(string, string, bool)> needs = [];
            for (int at = 0; at < count; at++)
            {
                ReadOnlySpan<byte> section = bytes.Slice((int)(sections + (at * size)), size);
                if (BinaryPrimitives.ReadUInt32LittleEndian(section[4..]) != VersionNeeds)
                {
                    continue;
                }

                int offset = (int)BinaryPrimitives.ReadUInt64LittleEndian(section[24..]);
                int entries = (int)BinaryPrimitives.ReadUInt32LittleEndian(section[44..]);
                ReadOnlySpan<byte> names = Section(bytes, sections, size, (int)BinaryPrimitives.ReadUInt32LittleEndian(section[40..]));
                for (int need = 0, entry = offset; need < entries; need++)
                {
                    string file = Text(names, BinaryPrimitives.ReadUInt32LittleEndian(bytes[(entry + 4)..]));
                    int versions = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(entry + 2)..]);
                    for (int version = 0, aux = entry + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(entry + 8)..]); version < versions; version++)
                    {
                        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(aux + 4)..]);
                        needs.Add((file, Text(names, BinaryPrimitives.ReadUInt32LittleEndian(bytes[(aux + 8)..])), (flags & Weak) != 0));
                        aux += (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(aux + 12)..]);
                    }

                    entry += (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(entry + 12)..]);
                }
            }

            return needs;
        }

        private static ReadOnlySpan<byte> Section(ReadOnlySpan<byte> bytes, long sections, int size, int index)
        {
            ReadOnlySpan<byte> section = bytes.Slice((int)(sections + (index * size)), size);
            return bytes.Slice((int)BinaryPrimitives.ReadUInt64LittleEndian(section[24..]), (int)BinaryPrimitives.ReadUInt64LittleEndian(section[32..]));
        }

        private static string Text(ReadOnlySpan<byte> names, uint at)
        {
            ReadOnlySpan<byte> rest = names[(int)at..];
            return Encoding.ASCII.GetString(rest[..rest.IndexOf((byte)0)]);
        }
    }
}
