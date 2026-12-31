using System.Buffers.Binary;
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game built on a Mac in the form macOS expects: an app, <c>Orbit.app</c>, a folder the Finder and
/// the Dock show as one thing, made from what the build put in a plain folder.
/// </summary>
/// <remarks>
/// <para>
/// Laid out as Apple lays out apps: the executable and the packages' libraries in
/// <c>Contents/MacOS</c>; the packs, notices and icon in <c>Contents/Resources</c>; and
/// <c>Contents/Info.plist</c> with its name and version from Player, bundle identifier, icon, the game
/// category and the oldest macOS it runs on. The executable finds its packs there
/// (<see cref="Player.HomeOf"/>).
/// </para>
/// <para>
/// The icon is Player's macOS layers on Apple's plate, or its Default Icon filling the plate
/// (<see cref="IconLayers"/>), as an <c>.icns</c> file with a PNG at each size the Finder and the
/// Dock use; without one in Player, the app has macOS's default.
/// </para>
/// <para>
/// On a Mac with Xcode the build gives it the same layers as an icon of Apple's newer layers too,
/// which macOS 26 shows with Liquid Glass, the <c>.icns</c> staying for the macOS before it: an Icon
/// Composer file (<see cref="GlassIcon"/>) that Xcode's <c>actool</c> compiles into
/// <c>Contents/Resources/Assets.car</c>, named by <c>CFBundleIconName</c>.
/// </para>
/// <para>
/// The caller signs it afterward (<see cref="IPlayerPublisher.Sign"/>): ad hoc, which Apple Silicon
/// requires to run anything, or by a team's certificate; and notarizes it where its profile asks
/// (<see cref="IPlayerPublisher.Notarize"/>), which a downloaded game needs for macOS to open it.
/// </para>
/// </remarks>
public static class MacBundle
{
    /// <summary>What an app's folder is called after its name.</summary>
    public const string Extension = ".app";

    /// <summary>The oldest macOS a game built here runs on: what .NET's runtime asks for.</summary>
    public const string MinimumSystem = "12.0";

    /// <summary>What an app's icon of Apple's newer layers is called, as Xcode calls its own: its Icon Composer file's name, and <c>CFBundleIconName</c>.</summary>
    public const string GlassIconName = "AppIcon";

    /// <summary>The asset catalog Xcode's <c>actool</c> compiles that icon into, in <c>Contents/Resources</c>.</summary>
    public const string AssetCatalog = "Assets.car";

    /// <summary>How many pixels square each of that icon's layers is: its canvas, which is the plate's whole.</summary>
    public const int GlassSize = 1024;

    /// <summary>The sizes its icon is made at, in pixels: each an entry of its own, or two, at twice its size for a Retina screen.</summary>
    public static IReadOnlyList<int> IconSizes { get; } = [16, 32, 64, 128, 256, 512, 1024];

    /// <summary>Each entry of an <c>.icns</c> file, by its type, and the size of its PNG: every size once, then the Retina ones, twice the size they stand for.</summary>
    private static readonly (string Type, int Size)[] IconEntries =
    [
        ("icp4", 16), ("icp5", 32), ("icp6", 64), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024),
        ("ic11", 32), ("ic12", 64), ("ic13", 256), ("ic14", 512),
    ];

    /// <summary>
    /// Makes <c>name.app</c> in <paramref name="folder"/> of what a build put there - the executable
    /// called <paramref name="name"/>, the packages' libraries, the packs and the notices, each moved
    /// into it - with its <c>Info.plist</c> and its icon; an app made there before goes first.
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
    /// Writes a Mac app's icon of Apple's newer layers into <paramref name="folder"/> as Icon
    /// Composer writes one, and says where it is: <c>AppIcon.icon</c>, its <c>icon.json</c> and its
    /// layers' images, the foreground in front, of glass, a background's image behind it, not, both
    /// on <paramref name="color"/>, for a Mac alone. One written there before goes first.
    /// </summary>
    /// <param name="folder">Where it goes.</param>
    /// <param name="background">The background's image, <see cref="GlassSize"/> square, as a PNG (<see cref="LayeredIcon.MacLayerPng"/>); null for <paramref name="color"/> alone.</param>
    /// <param name="color">What is under the layers, <c>0xRRGGBBAA</c>, opaque.</param>
    /// <param name="foreground">The foreground's image, as the background's; null for none.</param>
    /// <exception cref="IOException">It could not be written.</exception>
    public static string GlassIcon(string folder, byte[]? background, uint color, byte[]? foreground)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        string icon = Path.Combine(folder, GlassIconName + ".icon");
        if (Directory.Exists(icon))
        {
            Directory.Delete(icon, recursive: true);
        }

        string assets = Directory.CreateDirectory(Path.Combine(icon, "Assets")).FullName;
        var groups = new JsonArray();
        foreach ((string name, byte[]? image, bool glass) in (ReadOnlySpan<(string, byte[]?, bool)>)[("foreground", foreground, true), ("background", background, false)])
        {
            if (image is null)
            {
                continue;
            }

            File.WriteAllBytes(Path.Combine(assets, name + ".png"), image);
            groups.Add((JsonNode)new JsonObject
            {
                ["layers"] = new JsonArray(new JsonObject { ["glass"] = glass, ["image-name"] = name + ".png", ["name"] = name }),
            });
        }

        // Icon Composer's colors: a color space, then red, green, blue and alpha, five places each.
        string Part(int shift) => (((color >> shift) & 0xFF) / 255.0).ToString("F5", CultureInfo.InvariantCulture);
        var said = new JsonObject
        {
            ["fill"] = new JsonObject { ["solid"] = $"srgb:{Part(24)},{Part(16)},{Part(8)},1.00000" },
            ["groups"] = groups,
            ["supported-platforms"] = new JsonObject { ["squares"] = new JsonArray("macOS") },
        };
        File.WriteAllText(Path.Combine(icon, "icon.json"), said.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        return icon;
    }

    /// <summary>
    /// An <c>.icns</c> file of PNGs by their size: the icon at each size it has, at every entry that
    /// size is - a size and twice another's, for a Retina screen - each its type, its length and its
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
