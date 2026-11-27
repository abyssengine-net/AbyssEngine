using System.Buffers.Binary;
using System.Security;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game built on a Mac as macOS expects one: an app, <c>Orbit.app</c>, a folder the Finder and the
/// Dock show as one thing, made of what the build put in a plain folder.
/// </summary>
/// <remarks>
/// <para>
/// <b>Inside it</b>, as Apple lays an app out: in <c>Contents/MacOS</c> the executable and the
/// packages' libraries, the code; in <c>Contents/Resources</c> the packs, the notices and the icon;
/// and <c>Contents/Info.plist</c>, which says what it is — its name and its version from Player, its
/// bundle identifier, its icon, that it is a game, and the oldest macOS it runs on. The executable
/// finds its packs there (<see cref="Player.HomeOf"/>).
/// </para>
/// <para>
/// <b>Its icon</b> is Player's macOS layers on Apple's plate, or its Default Icon filling the plate
/// (<see cref="IconLayers"/>), as an <c>.icns</c> file holding it at each size the Finder and the Dock
/// ask for, each a PNG; an app with no icon in Player has macOS's own.
/// </para>
/// <para>
/// <b>Signed</b> after, by whoever made it (<see cref="IPlayerPublisher.Sign"/>): ad hoc, which a Mac
/// with Apple Silicon needs to run anything; one that is notarized as well, which a game downloaded
/// needs to open without macOS asking, comes later, with a developer's own Apple account.
/// </para>
/// </remarks>
public static class MacBundle
{
    /// <summary>What an app's folder is called after its name.</summary>
    public const string Extension = ".app";

    /// <summary>The oldest macOS a game built here runs on: what .NET's runtime asks for.</summary>
    public const string MinimumSystem = "12.0";

    /// <summary>The sizes its icon is made at, in pixels: each an entry of its own, or two, at twice its size for a Retina screen.</summary>
    public static IReadOnlyList<int> IconSizes { get; } = [16, 32, 64, 128, 256, 512, 1024];

    /// <summary>Each entry of an <c>.icns</c> file, by its type, and the size of its PNG: every size once, then the Retina ones, twice the size they stand for.</summary>
    private static readonly (string Type, int Size)[] IconEntries =
    [
        ("icp4", 16), ("icp5", 32), ("icp6", 64), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024),
        ("ic11", 32), ("ic12", 64), ("ic13", 256), ("ic14", 512),
    ];

    /// <summary>
    /// Makes <c>name.app</c> in <paramref name="folder"/> of what a build put there — the executable
    /// called <paramref name="name"/>, the packages' libraries, the packs and the notices, each moved
    /// into it — with its <c>Info.plist</c> and its icon; an app made there before goes first.
    /// </summary>
    /// <param name="folder">Where the build put the game, and where the app goes.</param>
    /// <param name="name">What the executable is called, and the app.</param>
    /// <param name="player">The game's Player, which the app says its name, version and identifier from.</param>
    /// <param name="icons">Its icon as a PNG at each of <see cref="IconSizes"/>; none for macOS's own.</param>
    /// <returns>The app, its whole path.</returns>
    /// <exception cref="IOException">The executable is not there, or a file could not be moved or written.</exception>
    public static string Make(string folder, string name, PlayerSettings player, IReadOnlyDictionary<int, byte[]> icons)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(icons);

        string executable = Path.Combine(folder, name);
        if (!File.Exists(executable))
        {
            throw new IOException($"{executable}, the executable, is not there to make an app of");
        }

        string app = Path.Combine(folder, name + Extension);
        if (Directory.Exists(app))
        {
            Directory.Delete(app, recursive: true);
        }

        string contents = Path.Combine(app, "Contents");
        string code = Path.Combine(contents, "MacOS");
        string resources = Path.Combine(contents, "Resources");
        Directory.CreateDirectory(code);
        Directory.CreateDirectory(resources);

        File.Move(executable, Path.Combine(code, name));
        foreach (string library in Directory.EnumerateFiles(folder, "*.dylib"))
        {
            File.Move(library, Path.Combine(code, Path.GetFileName(library)));
        }

        foreach (string pack in Directory.EnumerateFiles(folder, "*" + Pack.Extension))
        {
            File.Move(pack, Path.Combine(resources, Path.GetFileName(pack)));
        }

        string notices = Path.Combine(folder, ThirdPartyNotices.FileName);
        if (File.Exists(notices))
        {
            File.Move(notices, Path.Combine(resources, ThirdPartyNotices.FileName));
        }

        string? icon = null;
        if (icons.Count > 0)
        {
            icon = name + ".icns";
            File.WriteAllBytes(Path.Combine(resources, icon), Icns(icons));
        }

        File.WriteAllText(Path.Combine(contents, "Info.plist"), InfoPlist(player, name, icon), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(contents, "PkgInfo"), "APPL????");
        return app;
    }

    /// <summary>
    /// What an app's <c>Info.plist</c> says of it: its name and its version from Player, its bundle
    /// identifier, its executable, its icon, that it is a game, and the oldest macOS it runs on.
    /// </summary>
    /// <param name="player">The game's Player.</param>
    /// <param name="name">What the executable is called.</param>
    /// <param name="icon">Its icon's file in <c>Contents/Resources</c>; null for none.</param>
    public static string InfoPlist(PlayerSettings player, string name, string? icon)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentException.ThrowIfNullOrEmpty(name);

        string product = player.ProductOr(name);
        string version = string.Join('.', player.FileVersion.Take(3));
        string identifier = player.EffectiveMacBundleIdentifier is { Length: > 0 } effective
            ? effective
            : throw new InvalidOperationException(GameBuilder.NoBundleIdentifier);
        return Plist(
        [
            ("CFBundleDevelopmentRegion", "en"),
            ("CFBundleDisplayName", product),
            ("CFBundleExecutable", name),
            ("CFBundleIconFile", icon),
            ("CFBundleIdentifier", identifier),
            ("CFBundleInfoDictionaryVersion", "6.0"),
            ("CFBundleName", product),
            ("CFBundlePackageType", "APPL"),
            ("CFBundleShortVersionString", version),
            ("CFBundleVersion", version),
            ("LSApplicationCategoryType", "public.app-category.games"),
            ("LSMinimumSystemVersion", MinimumSystem),
            ("NSHighResolutionCapable", true),
            ("NSHumanReadableCopyright", player.CopyrightFor(DateTime.Now.Year) is { Length: > 0 } copyright ? copyright : null),
        ]);
    }

    /// <summary>
    /// An <c>Info.plist</c> of its entries in their order, each a text or a yes or no, escaped so XML
    /// holds it; an entry with nothing is left out.
    /// </summary>
    internal static string Plist(IEnumerable<(string Key, object? Value)> entries)
    {
        var plist = new StringBuilder();
        plist.Append("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>

            """);

        foreach ((string key, object? value) in entries)
        {
            switch (value)
            {
                case string text:
                    plist.Append("\t<key>").Append(key).Append("</key>\n\t<string>").Append(SecurityElement.Escape(text)).Append("</string>\n");
                    break;
                case bool yes:
                    plist.Append("\t<key>").Append(key).Append("</key>\n\t").Append(yes ? "<true/>" : "<false/>").Append('\n');
                    break;
            }
        }

        plist.Append("</dict>\n</plist>\n");
        return plist.ToString();
    }

    /// <summary>
    /// An <c>.icns</c> file of PNGs by their size: the icon at each size it has, at every entry that
    /// size is — a size and twice another's, for a Retina screen — each its type, its length and its
    /// PNG, after the file's own type and length; a size it lacks is left out.
    /// </summary>
    /// <param name="pngs">Each size's PNG, by its size in pixels.</param>
    public static byte[] Icns(IReadOnlyDictionary<int, byte[]> pngs)
    {
        ArgumentNullException.ThrowIfNull(pngs);

        using var file = new MemoryStream();
        byte[] length = new byte[4];

        void Header(string type, int size)
        {
            file.Write(Encoding.ASCII.GetBytes(type));
            BinaryPrimitives.WriteInt32BigEndian(length, size);
            file.Write(length);
        }

        Header("icns", 0);
        foreach ((string type, int size) in IconEntries)
        {
            if (pngs.TryGetValue(size, out byte[]? png))
            {
                Header(type, 8 + png.Length);
                file.Write(png);
            }
        }

        byte[] made = file.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(made.AsSpan(4), made.Length);
        return made;
    }
}
