using System.Security;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game built for iOS as iOS takes one: an app, <c>Orbit.app</c>, made of what the build put in a
/// plain folder, for the Simulator or for an iPhone or an iPad.
/// </summary>
/// <remarks>
/// <para>
/// <b>Flat</b>, as iOS lays an app out, unlike a Mac's: the executable, the packs, the notices and
/// <c>Info.plist</c> side by side. The executable finds its packs beside it
/// (<see cref="Player.HomeOf"/>).
/// </para>
/// <para>
/// <b>Its <c>Info.plist</c></b> says what it is: its name and its version from Player, its bundle
/// identifier, the oldest iOS it runs on, iPhone and iPad, which way it is held, whether the status
/// bar shows, and which SDK it was built with. It names a launch screen of nothing: without one, iOS
/// runs an app at an old iPhone's size, with bars round it.
/// </para>
/// <para>
/// <b>Signed</b> after, by whoever made it: ad hoc for the Simulator, which takes that
/// (<see cref="IPlayerPublisher.Sign"/>); for a device, by the team's identity, with the entitlements
/// its provisioning profile grants, the profile inside it (<see cref="IPlayerPublisher.SignForDevice"/>,
/// <see cref="IOSSigning"/>).
/// </para>
/// </remarks>
public static class IOSBundle
{
    /// <summary>The oldest iOS a game built here runs on: every iPhone from the XS and XR; see <c>dotnet/build/Abyss.IOS.targets</c>.</summary>
    public const string MinimumSystem = "18.0";

    /// <summary>
    /// Makes <c>name.app</c> in <paramref name="folder"/> of what a build put there — the executable
    /// called <paramref name="name"/>, the packs and the notices, each moved into it — with its
    /// <c>Info.plist</c>; an app made there before goes first.
    /// </summary>
    /// <param name="folder">Where the build put the game, and where the app goes.</param>
    /// <param name="name">What the executable is called, and the app.</param>
    /// <param name="ios">The app, as Player says, and the Xcode it was built with.</param>
    /// <param name="player">The game's Player, which the app says its name and copyright from.</param>
    /// <returns>The app, its whole path.</returns>
    /// <exception cref="IOException">The executable is not there, or a file could not be moved or written.</exception>
    public static string Make(string folder, string name, IOSChoice ios, PlayerSettings player)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(ios);
        ArgumentNullException.ThrowIfNull(player);

        string executable = Path.Combine(folder, name);
        if (!File.Exists(executable))
        {
            throw new IOException($"{executable}, the executable, is not there to make an app of");
        }

        string app = Path.Combine(folder, name + MacBundle.Extension);
        if (Directory.Exists(app))
        {
            Directory.Delete(app, recursive: true);
        }

        Directory.CreateDirectory(app);
        File.Move(executable, Path.Combine(app, name));
        foreach (string pack in Directory.EnumerateFiles(folder, "*" + Pack.Extension))
        {
            File.Move(pack, Path.Combine(app, Path.GetFileName(pack)));
        }

        string notices = Path.Combine(folder, ThirdPartyNotices.FileName);
        if (File.Exists(notices))
        {
            File.Move(notices, Path.Combine(app, ThirdPartyNotices.FileName));
        }

        File.WriteAllText(Path.Combine(app, "Info.plist"), InfoPlist(ios, player, name), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(app, "PkgInfo"), "APPL????");

        // For a device, the profile that lets it run there, where iOS looks for it.
        if (ios.Signed is { } signed)
        {
            File.Copy(signed.Profile.Path, Path.Combine(app, ProfileName));
        }

        return app;
    }

    /// <summary>The name of the app icon set in the asset catalog an app's icon is compiled from, as Xcode names its own.</summary>
    public const string IconSet = "AppIcon";

    /// <summary>
    /// Writes the asset catalog an iOS app's icon is compiled from into <paramref name="folder"/>,
    /// and says where it is: <c>Assets.xcassets</c>, its app icon set of one image, <paramref name="icon"/>,
    /// 1024 pixels square, which Xcode makes every size an iPhone and an iPad show from. A catalog
    /// written there before goes first.
    /// </summary>
    /// <exception cref="IOException">It could not be written.</exception>
    public static string IconCatalog(string folder, byte[] icon)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(icon);

        string catalog = Path.Combine(folder, "Assets.xcassets");
        if (Directory.Exists(catalog))
        {
            Directory.Delete(catalog, recursive: true);
        }

        string set = Path.Combine(catalog, IconSet + ".appiconset");
        Directory.CreateDirectory(set);
        const string Info = "\"info\" : { \"author\" : \"xcode\", \"version\" : 1 }";
        File.WriteAllText(Path.Combine(catalog, "Contents.json"), $"{{\n  {Info}\n}}\n");
        File.WriteAllBytes(Path.Combine(set, "icon.png"), icon);
        File.WriteAllText(
            Path.Combine(set, "Contents.json"),
            $"{{\n  \"images\" : [\n    {{ \"filename\" : \"icon.png\", \"idiom\" : \"universal\", \"platform\" : \"ios\", \"size\" : \"{LayeredIcon.IOSSize}x{LayeredIcon.IOSSize}\" }}\n  ],\n  {Info}\n}}\n");
        return catalog;
    }

    /// <summary>
    /// Adds to the app's <c>Info.plist</c> what Xcode's <c>actool</c> wrote of the icon it compiled
    /// into the app, its partial <c>Info.plist</c> <paramref name="partial"/>: the icon set's name and
    /// files, for an iPhone and an iPad. A key the app's says already is left as it is.
    /// </summary>
    /// <exception cref="IOException">Either could not be read, or the app's could not be written.</exception>
    /// <exception cref="System.Xml.XmlException">The partial one is no plist.</exception>
    public static void AddToInfoPlist(string app, string partial)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentException.ThrowIfNullOrEmpty(partial);

        string file = Path.Combine(app, "Info.plist");
        string plist = File.ReadAllText(file);
        var said = System.Xml.Linq.XDocument.Parse(plist).Root?.Element("dict")?.Elements("key").Select(key => key.Value).ToHashSet(StringComparer.Ordinal) ?? [];
        var added = new StringBuilder();
        foreach (System.Xml.Linq.XElement key in System.Xml.Linq.XDocument.Load(partial).Root?.Element("dict")?.Elements("key") ?? [])
        {
            if (!said.Contains(key.Value) && key.ElementsAfterSelf().FirstOrDefault() is { } value)
            {
                // Written as the rest of it is, a tab deep, empty elements as <true/>.
                added.Append('\t').Append(key).Append("\n\t").Append(value.ToString().Replace("\n", "\n\t", StringComparison.Ordinal).Replace(" />", "/>", StringComparison.Ordinal)).Append('\n');
            }
        }

        int end = plist.LastIndexOf("</dict>", StringComparison.Ordinal);
        if (added.Length > 0 && end >= 0)
        {
            File.WriteAllText(file, plist[..end] + added + plist[end..], new UTF8Encoding(false));
        }
    }

    /// <summary>What an app for a device carries its provisioning profile as.</summary>
    public const string ProfileName = "embedded.mobileprovision";

    /// <summary>Whether the iOS app <paramref name="app"/> is for an iPhone or an iPad, as its <c>Info.plist</c> says, rather than for the Simulator.</summary>
    /// <param name="app">An iOS app, its whole path.</param>
    public static bool ForDevice(string app)
    {
        ArgumentNullException.ThrowIfNull(app);
        string plist = Path.Combine(app, "Info.plist");
        return File.Exists(plist) && File.ReadAllText(plist).Contains("<string>iPhoneOS</string>", StringComparison.Ordinal);
    }

    /// <summary>
    /// The bundle identifier the iOS app <paramref name="app"/> was built with, as its
    /// <c>Info.plist</c> says it, which a device or the Simulator starts it by; null where it says none.
    /// </summary>
    /// <param name="app">An iOS app, its whole path.</param>
    public static string? Identifier(string app)
    {
        ArgumentNullException.ThrowIfNull(app);
        string plist = Path.Combine(app, "Info.plist");
        if (!File.Exists(plist))
        {
            return null;
        }

        try
        {
            return System.Xml.Linq.XDocument.Load(plist, System.Xml.Linq.LoadOptions.None).Root?.Element("dict")?
                .Elements("key").FirstOrDefault(key => key.Value == "CFBundleIdentifier")?
                .ElementsAfterSelf().FirstOrDefault()?.Value is { Length: > 0 } identifier ? identifier : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="path"/> is an iOS app: a folder with its <c>Info.plist</c> at its top, where a Mac app's is in <c>Contents</c>.</summary>
    /// <param name="path">A built game, its whole path.</param>
    public static bool IsApp(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(MacBundle.Extension, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(path, "Info.plist"))
            && !Directory.Exists(Path.Combine(path, "Contents"));
    }

    /// <summary>
    /// What an iOS app's <c>Info.plist</c> says of it: its name and its version from Player, its
    /// bundle identifier and executable, iPhone and iPad, the oldest iOS it runs on, which way it is
    /// held, its status bar, its launch screen, and the SDK and platform it was built for.
    /// </summary>
    /// <param name="ios">The app, as Player says, and the Xcode it was built with.</param>
    /// <param name="player">The game's Player.</param>
    /// <param name="name">What the executable is called.</param>
    public static string InfoPlist(IOSChoice ios, PlayerSettings player, string name)
    {
        ArgumentNullException.ThrowIfNull(ios);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentException.ThrowIfNullOrEmpty(name);

        string product = player.ProductOr(name);
        string version = string.Join('.', player.FileVersion.Take(3));
        var plist = new StringBuilder();
        plist.Append("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>

            """);

        void Entry(string key, string value) =>
            plist.Append("\t<key>").Append(key).Append("</key>\n\t<string>").Append(SecurityElement.Escape(value)).Append("</string>\n");
        void Flag(string key, bool value) =>
            plist.Append("\t<key>").Append(key).Append(value ? "</key>\n\t<true/>\n" : "</key>\n\t<false/>\n");
        void Strings(string key, IEnumerable<string> values)
        {
            plist.Append("\t<key>").Append(key).Append("</key>\n\t<array>\n");
            foreach (string value in values)
            {
                plist.Append("\t\t<string>").Append(value).Append("</string>\n");
            }

            plist.Append("\t</array>\n");
        }

        Entry("CFBundleDevelopmentRegion", "en");
        Entry("CFBundleDisplayName", product);
        Entry("CFBundleExecutable", name);
        Entry("CFBundleIdentifier", ios.BundleIdentifier);
        Entry("CFBundleInfoDictionaryVersion", "6.0");
        Entry("CFBundleName", product);
        Entry("CFBundlePackageType", "APPL");
        Entry("CFBundleShortVersionString", version);
        Strings("CFBundleSupportedPlatforms", [ios.Simulator ? "iPhoneSimulator" : "iPhoneOS"]);
        Entry("CFBundleVersion", version);
        Entry("DTPlatformName", ios.SdkName);
        Entry("DTPlatformVersion", ios.Tools.Sdk);
        Entry("DTSDKName", ios.SdkName + ios.Tools.Sdk);
        Flag("LSRequiresIPhoneOS", true);
        Entry("MinimumOSVersion", MinimumSystem);
        if (player.CopyrightFor(DateTime.Now.Year) is { Length: > 0 } copyright)
        {
            Entry("NSHumanReadableCopyright", copyright);
        }

        // iPhone and iPad, as UIKit numbers them.
        plist.Append("\t<key>UIDeviceFamily</key>\n\t<array>\n\t\t<integer>1</integer>\n\t\t<integer>2</integer>\n\t</array>\n");
        plist.Append("\t<key>UILaunchScreen</key>\n\t<dict/>\n");
        if (!ios.Simulator)
        {
            Strings("UIRequiredDeviceCapabilities", ["arm64"]);
        }

        // The whole screen, so an iPad does not offer to share it, which would ask for every way of
        // holding it; and the status bar as Player says, which the plist decides rather than the
        // window's controller, winit's, whose own answer is to show it.
        Flag("UIRequiresFullScreen", true);
        Flag("UIStatusBarHidden", ios.StatusBarHidden);
        Flag("UIViewControllerBasedStatusBarAppearance", false);
        Strings("UISupportedInterfaceOrientations", Orientations(ios.Orientation, pad: false));
        Strings("UISupportedInterfaceOrientations~ipad", Orientations(ios.Orientation, pad: true));

        plist.Append("</dict>\n</plist>\n");
        return plist.ToString();
    }

    /// <summary>
    /// The ways UIKit lets an app be held for an orientation: on its side either way round; upright,
    /// and on an iPad upside down too, as an iPhone with a notch never is; or any of them.
    /// </summary>
    public static IReadOnlyList<string> Orientations(ScreenOrientation orientation, bool pad)
    {
        string[] side = ["UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight"];
        string[] upright = pad ? ["UIInterfaceOrientationPortrait", "UIInterfaceOrientationPortraitUpsideDown"] : ["UIInterfaceOrientationPortrait"];
        return orientation switch
        {
            ScreenOrientation.Portrait => upright,
            ScreenOrientation.Auto => [.. upright, .. side],
            _ => side,
        };
    }
}
