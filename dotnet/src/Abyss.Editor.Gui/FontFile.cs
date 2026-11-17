using System.Buffers.Binary;

namespace Abyss.Editor.Gui;

/// <summary>What a TrueType file says about the lines it is set in, read from the file itself.</summary>
internal static class FontFile
{
    /// <summary>
    /// How far the typeface reaches above its baseline and below it, in its own units.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ascender and the descender of the horizontal header, <c>hhea</c>: signed, big-endian,
    /// four and six bytes in. That is where Dear ImGui's rasterizer reads them (Dear ImGui 1.91.6,
    /// <c>imstb_truetype.h:2641-2642</c>), and a size in pixels is the distance from one to the
    /// other (<c>:2665-2669</c>, which <c>imgui_draw.cpp:2973</c> rasterizes by).
    /// </para>
    /// <para>
    /// Read here rather than asked of the library, because the library gives a font's ascent and
    /// descent only rounded to whole pixels, and where an icon's middle is needs them exactly.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">If the file has no horizontal header.</exception>
    public static (short Ascender, short Descender) VerticalMetrics(string path)
    {
        using FileStream file = File.OpenRead(path);

        Span<byte> offsets = stackalloc byte[12];
        file.ReadExactly(offsets);
        int tables = BinaryPrimitives.ReadUInt16BigEndian(offsets[4..]);

        Span<byte> record = stackalloc byte[16];
        Span<byte> header = stackalloc byte[8];
        for (int table = 0; table < tables; table++)
        {
            file.ReadExactly(record);
            if (record[..4].SequenceEqual("hhea"u8))
            {
                file.Position = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
                file.ReadExactly(header);
                return (
                    BinaryPrimitives.ReadInt16BigEndian(header[4..]),
                    BinaryPrimitives.ReadInt16BigEndian(header[6..]));
            }
        }

        throw new InvalidDataException($"{path} has no horizontal header, so it is not a font the interface can draw with");
    }

    /// <summary>How many faces a file holds: a collection's (<c>.ttc</c>) count, else one.</summary>
    public static int FaceCount(ReadOnlySpan<byte> file) =>
        file.Length >= 12 && file[..4].SequenceEqual("ttcf"u8) ? (int)BinaryPrimitives.ReadUInt32BigEndian(file[8..]) : 1;

    /// <summary>
    /// The face of a collection whose family, as its <c>name</c> table writes it in US English, is
    /// <paramref name="family"/>: <c>Yu Gothic UI</c> is the second of <c>YuGothR.ttc</c>. Null where
    /// none is.
    /// </summary>
    public static int? FaceNamed(ReadOnlySpan<byte> file, string family)
    {
        for (int face = 0; face < FaceCount(file); face++)
        {
            if (string.Equals(FamilyOf(file, face), family, StringComparison.OrdinalIgnoreCase))
            {
                return face;
            }
        }

        return null;
    }

    /// <summary>
    /// A face's units per em, from its <c>head</c> table, and its ascender and descender, from
    /// <c>hhea</c>, as <see cref="VerticalMetrics"/> reads them.
    /// </summary>
    /// <exception cref="InvalidDataException">If the face has either table missing.</exception>
    public static (int UnitsPerEm, short Ascender, short Descender) Metrics(ReadOnlySpan<byte> file, int face)
    {
        int head = Table(file, face, "head"u8) ?? throw new InvalidDataException("the font has no header");
        int hhea = Table(file, face, "hhea"u8) ?? throw new InvalidDataException("the font has no horizontal header");
        return (
            BinaryPrimitives.ReadUInt16BigEndian(file[(head + 18)..]),
            BinaryPrimitives.ReadInt16BigEndian(file[(hhea + 4)..]),
            BinaryPrimitives.ReadInt16BigEndian(file[(hhea + 6)..]));
    }

    /// <summary>
    /// Marks each character of the Basic Multilingual Plane a face has a glyph of, from its
    /// character map: the Windows Unicode or Unicode platform's subtable, format 4 or 12, as Dear
    /// ImGui's rasterizer reads it (Dear ImGui 1.91.6, <c>imstb_truetype.h:1503-1560</c>).
    /// </summary>
    /// <param name="file">The font file.</param>
    /// <param name="face">Which of its faces.</param>
    /// <param name="has">A flag a character, 65,536 of them, set where the face has the character.</param>
    public static void Characters(ReadOnlySpan<byte> file, int face, Span<bool> has)
    {
        if (Table(file, face, "cmap"u8) is not { } cmap)
        {
            return;
        }

        int subtables = BinaryPrimitives.ReadUInt16BigEndian(file[(cmap + 2)..]);
        for (int at = 0; at < subtables; at++)
        {
            int record = cmap + 4 + (8 * at);
            int platform = BinaryPrimitives.ReadUInt16BigEndian(file[record..]);
            int encoding = BinaryPrimitives.ReadUInt16BigEndian(file[(record + 2)..]);
            if (!(platform == 0 || (platform == 3 && encoding is 1 or 10)))
            {
                continue;
            }

            int table = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(file[(record + 4)..]);
            switch (BinaryPrimitives.ReadUInt16BigEndian(file[table..]))
            {
                case 4:
                    MarkSegments(file, table, has);
                    break;
                case 12:
                    int groups = (int)BinaryPrimitives.ReadUInt32BigEndian(file[(table + 12)..]);
                    for (int group = 0; group < groups; group++)
                    {
                        int start = (int)BinaryPrimitives.ReadUInt32BigEndian(file[(table + 16 + (12 * group))..]);
                        int end = (int)BinaryPrimitives.ReadUInt32BigEndian(file[(table + 20 + (12 * group))..]);
                        for (int code = start; code <= Math.Min(end, 0xFFFF); code++)
                        {
                            has[code] = true;
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Whether a face has outlines Dear ImGui's rasterizer reads: TrueType's (<c>glyf</c>) or the
    /// first Compact Font Format's (<c>CFF </c>) (Dear ImGui 1.91.6, <c>imstb_truetype.h:1418-1460</c>).
    /// macOS's PingFang has neither, only Apple's own <c>hvgl</c>, and a face the rasterizer cannot read
    /// stops the editor as the atlas is built.
    /// </summary>
    public static bool HasOutlines(ReadOnlySpan<byte> file, int face) =>
        Table(file, face, "glyf"u8) is not null || Table(file, face, "CFF "u8) is not null;

    /// <summary>A format 4 subtable's characters: segments of codes, each to a glyph by a delta or a list, glyph zero being none.</summary>
    private static void MarkSegments(ReadOnlySpan<byte> file, int table, Span<bool> has)
    {
        int segments = BinaryPrimitives.ReadUInt16BigEndian(file[(table + 6)..]) / 2;
        int ends = table + 14;
        int starts = ends + (2 * segments) + 2;
        int deltas = starts + (2 * segments);
        int offsets = deltas + (2 * segments);
        for (int segment = 0; segment < segments; segment++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(file[(ends + (2 * segment))..]);
            int start = BinaryPrimitives.ReadUInt16BigEndian(file[(starts + (2 * segment))..]);
            short delta = BinaryPrimitives.ReadInt16BigEndian(file[(deltas + (2 * segment))..]);
            int offset = BinaryPrimitives.ReadUInt16BigEndian(file[(offsets + (2 * segment))..]);
            for (int code = start; code <= end && code != 0xFFFF; code++)
            {
                int glyph = offset == 0
                    ? (code + delta) & 0xFFFF
                    : BinaryPrimitives.ReadUInt16BigEndian(file[(offsets + (2 * segment) + offset + (2 * (code - start)))..]);
                if (offset != 0 && glyph != 0)
                {
                    glyph = (glyph + delta) & 0xFFFF;
                }

                has[code] |= glyph != 0;
            }
        }
    }

    /// <summary>A face's family name: the typographic one (16) where it has it, else the family (1), Windows US English.</summary>
    private static string? FamilyOf(ReadOnlySpan<byte> file, int face)
    {
        if (Table(file, face, "name"u8) is not { } name)
        {
            return null;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(file[(name + 2)..]);
        int strings = name + BinaryPrimitives.ReadUInt16BigEndian(file[(name + 4)..]);
        string? family = null;
        for (int at = 0; at < count; at++)
        {
            int record = name + 6 + (12 * at);
            if (BinaryPrimitives.ReadUInt16BigEndian(file[record..]) != 3 || BinaryPrimitives.ReadUInt16BigEndian(file[(record + 4)..]) != 0x409)
            {
                continue;
            }

            int id = BinaryPrimitives.ReadUInt16BigEndian(file[(record + 6)..]);
            if (id is not (1 or 16))
            {
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(file[(record + 8)..]);
            int offset = BinaryPrimitives.ReadUInt16BigEndian(file[(record + 10)..]);
            string text = System.Text.Encoding.BigEndianUnicode.GetString(file.Slice(strings + offset, length));
            if (id == 16)
            {
                return text;
            }

            family = text;
        }

        return family;
    }

    /// <summary>Where a face's table starts in the file, or null where the face has none of that tag.</summary>
    private static int? Table(ReadOnlySpan<byte> file, int face, ReadOnlySpan<byte> tag)
    {
        int directory = file[..4].SequenceEqual("ttcf"u8) ? (int)BinaryPrimitives.ReadUInt32BigEndian(file[(12 + (4 * face))..]) : 0;
        int tables = BinaryPrimitives.ReadUInt16BigEndian(file[(directory + 4)..]);
        for (int at = 0; at < tables; at++)
        {
            int record = directory + 12 + (16 * at);
            if (file.Slice(record, 4).SequenceEqual(tag))
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(file[(record + 8)..]);
            }
        }

        return null;
    }
}
