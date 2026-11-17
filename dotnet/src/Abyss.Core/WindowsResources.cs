using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// What a built game's Windows executable says of itself — in Explorer's Details tab and its
/// Properties — as its version information holds it.
/// </summary>
/// <param name="Company">Who makes it: <c>CompanyName</c>.</param>
/// <param name="Product">What it is called: <c>ProductName</c>.</param>
/// <param name="Description">What it is: <c>FileDescription</c>, which Explorer shows first.</param>
/// <param name="Copyright"><c>LegalCopyright</c>.</param>
/// <param name="Version">Its version as written, <c>0.1.0</c>: <c>ProductVersion</c>.</param>
/// <param name="FileVersion">Its version as Windows' four numbers: <c>FileVersion</c>, and the numbers Windows compares.</param>
/// <param name="FileName">What the executable is called, <c>Orbit.exe</c>: <c>OriginalFilename</c>.</param>
public sealed record WindowsDetails(
    string Company,
    string Product,
    string Description,
    string Copyright,
    string Version,
    IReadOnlyList<int> FileVersion,
    string FileName)
{
    /// <summary>The details a game's Player gives its executable.</summary>
    /// <param name="player">The game's Player.</param>
    /// <param name="name">What the executable is called, without its extension.</param>
    /// <param name="year">The year its copyright says, where Player leaves that to the build.</param>
    public static WindowsDetails Of(PlayerSettings player, string name, int year)
    {
        ArgumentNullException.ThrowIfNull(player);

        return new WindowsDetails(
            player.Company,
            player.ProductOr(name),
            player.DescriptionOr(name),
            player.CopyrightFor(year),
            player.Version,
            player.FileVersion,
            name + ".exe");
    }
}

/// <summary>
/// The resources a built game's Windows executable carries — its version information and its icon —
/// as a compiled resource file, <c>.res</c>, which the linker takes as it takes an object.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written here rather than by the resource compiler</b>, whose input is a script in a language
/// of its own: the file is a run of entries, each a header saying its type, its number and its
/// size, then its bytes, every one on a four-byte boundary; the version information is a tree of
/// blocks, each its length, its value's length, a key in UTF-16 and its value.
/// </para>
/// <para>
/// <b>The icon a PNG at every size</b>, which an icon may hold at any size since Windows Vista: one
/// image resource a size, and the group naming them all as resource 1 — the one Explorer shows the
/// executable by, and the one the game's window is given (<see cref="World.SetWindowIconFromExecutable"/>).
/// </para>
/// </remarks>
public static class WindowsResources
{
    /// <summary>The number the icon group is written as, which Explorer and the game's window read.</summary>
    public const int IconGroup = 1;

    private const ushort Icon = 3;
    private const ushort GroupIcon = 14;
    private const ushort Version = 16;
    private const ushort English = 0x0409;
    private const ushort Unicode = 1200;

    /// <summary>Writes the resources: the version information, and the icon at the sizes given, the largest first.</summary>
    /// <param name="path">The <c>.res</c> file, its whole path.</param>
    /// <param name="details">What the executable says of itself.</param>
    /// <param name="icons">The icon at each size, as a PNG; none for an executable with no icon of its own.</param>
    public static void Write(string path, WindowsDetails details, IReadOnlyList<(int Size, byte[] Png)> icons)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(icons);

        using var file = new MemoryStream();

        // A resource file starts with an empty entry, which says it is one of the 32-bit kind.
        Entry(file, 0, 0, [], 0);

        for (int at = 0; at < icons.Count; at++)
        {
            Entry(file, Icon, (ushort)(at + 1), icons[at].Png, English);
        }

        if (icons.Count > 0)
        {
            Entry(file, GroupIcon, IconGroup, Group(icons), English);
        }

        Entry(file, Version, 1, VersionInfo(details), English);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, file.ToArray());
    }

    /// <summary>One entry: its header — sizes, type, number, flags and language — then its bytes, on a four-byte boundary.</summary>
    private static void Entry(Stream into, ushort type, ushort name, byte[] data, ushort language)
    {
        Span<byte> header = stackalloc byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 32);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], type);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], name);

        // Data version, then the flags — moveable, pure, and for an icon discardable — and the language.
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], type == 0 ? (ushort)0 : type == Version ? (ushort)0x0030 : (ushort)0x1030);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], type == 0 ? (ushort)0 : language);
        into.Write(header);
        into.Write(data);
        Align(into);
    }

    /// <summary>The icon group: how many sizes there are, and each size's width, height, depth, length and number.</summary>
    private static byte[] Group(IReadOnlyList<(int Size, byte[] Png)> icons)
    {
        byte[] group = new byte[6 + (14 * icons.Count)];
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)icons.Count);

        for (int at = 0; at < icons.Count; at++)
        {
            Span<byte> entry = group.AsSpan(6 + (14 * at), 14);

            // 256 does not fit in a byte, and is written as nothing, as the format says.
            entry[0] = (byte)(icons[at].Size >= 256 ? 0 : icons[at].Size);
            entry[1] = entry[0];
            BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], 32);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)icons[at].Png.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)(at + 1));
        }

        return group;
    }

    /// <summary>The version information: the fixed numbers, the strings in English, and the language and code page they are in.</summary>
    private static byte[] VersionInfo(WindowsDetails details)
    {
        string fileVersion = string.Join('.', Four(details.FileVersion));
        (string Key, string Value)[] strings =
        [
            ("CompanyName", details.Company),
            ("FileDescription", details.Description),
            ("FileVersion", fileVersion),
            ("InternalName", Path.GetFileNameWithoutExtension(details.FileName)),
            ("LegalCopyright", details.Copyright),
            ("OriginalFilename", details.FileName),
            ("ProductName", details.Product),
            ("ProductVersion", details.Version),
        ];

        byte[][] texts = [.. strings.Select(pair => Block(pair.Key, Text(pair.Value), (ushort)(pair.Value.Length + 1), 1, []))];
        byte[] table = Block("040904B0", [], 0, 1, texts);
        byte[] stringFileInfo = Block("StringFileInfo", [], 0, 1, [table]);

        byte[] translation = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(translation, English);
        BinaryPrimitives.WriteUInt16LittleEndian(translation.AsSpan(2), Unicode);
        byte[] varFileInfo = Block("VarFileInfo", [], 0, 1, [Block("Translation", translation, 4, 0, [])]);

        return Block("VS_VERSION_INFO", Fixed(details), 52, 0, [stringFileInfo, varFileInfo]);
    }

    /// <summary>The fixed part: the signature, both versions as numbers, that it is an application for 32-bit Windows and later.</summary>
    private static byte[] Fixed(WindowsDetails details)
    {
        int[] file = Four(details.FileVersion);
        int[] product = Four(EngineVersion.Parts(details.Version));
        byte[] info = new byte[52];
        Span<byte> span = info;

        BinaryPrimitives.WriteUInt32LittleEndian(span, 0xFEEF04BD);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 0x00010000);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)((file[0] << 16) | (file[1] & 0xFFFF)));
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)((file[2] << 16) | (file[3] & 0xFFFF)));
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], (uint)((product[0] << 16) | (product[1] & 0xFFFF)));
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)((product[2] << 16) | (product[3] & 0xFFFF)));
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], 0x3F);
        BinaryPrimitives.WriteUInt32LittleEndian(span[32..], 0x00040004);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..], 1);
        return info;
    }

    /// <summary>
    /// One block of the version information: its length, its value's length, whether its value is
    /// text, its key, its value and its children, each of the last three on a four-byte boundary.
    /// </summary>
    private static byte[] Block(string key, byte[] value, ushort valueLength, ushort type, byte[][] children)
    {
        using var block = new MemoryStream();
        block.Write(new byte[6]);
        block.Write(Text(key));
        Align(block);
        block.Write(value);

        foreach (byte[] child in children)
        {
            Align(block);
            block.Write(child);
        }

        byte[] bytes = block.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), valueLength);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), type);
        return bytes;
    }

    /// <summary>UTF-16 and a zero after it.</summary>
    private static byte[] Text(string text) => Encoding.Unicode.GetBytes(text + "\0");

    private static int[] Four(IReadOnlyList<int> parts) => [.. Enumerable.Range(0, 4).Select(at => at < parts.Count ? Math.Clamp(parts[at], 0, ushort.MaxValue) : 0)];

    private static void Align(Stream stream)
    {
        while (stream.Length % 4 != 0)
        {
            stream.WriteByte(0);
        }
    }
}

/// <summary>A game's icon at the sizes an executable carries it, made by the engine.</summary>
public static class WindowsIcon
{
    /// <summary>
    /// The image at <paramref name="path"/> — a PNG, a JPEG, a BMP or a TGA — as a PNG icon
    /// <paramref name="size"/> pixels square: as it is where it is that size, and scaled to fit a
    /// transparent square otherwise.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read or is no image the engine decodes.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static unsafe byte[] Png(string path, int size)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);

        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_png(path, (uint)size, null, 0, &needed), nameof(AbyssFfi.abyss_icon_png));

        byte[] bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_png(path, (uint)size, output, needed, &needed), nameof(AbyssFfi.abyss_icon_png));
        }

        return bytes;
    }

    /// <summary>
    /// The same icon as <see cref="Png"/> makes, as its pixels: <paramref name="size"/> square, four
    /// bytes each, red first — what the editor shows it with before a build.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read or is not a PNG.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static unsafe byte[] Pixels(string path, int size)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);

        byte[] pixels = new byte[size * size * 4];
        fixed (byte* output = pixels)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_icon_pixels(path, (uint)size, output, (uint)pixels.Length), nameof(AbyssFfi.abyss_icon_pixels));
        }

        return pixels;
    }

    /// <summary>The engine's version as its Rust says it, which its C#'s, <see cref="EngineVersion.Current"/>, is held to.</summary>
    public static unsafe string EngineVersionOfRust()
    {
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_engine_version(null, 0, &needed), nameof(AbyssFfi.abyss_engine_version));

        byte[] bytes = new byte[needed];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_engine_version(output, needed, &needed), nameof(AbyssFfi.abyss_engine_version));
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
