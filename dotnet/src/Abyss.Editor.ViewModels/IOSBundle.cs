using System.Security;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game built for iOS in the form iOS takes: an app, <c>Orbit.app</c>, made from what the build put
/// in a plain folder, for the Simulator or for an iPhone or iPad.
/// </summary>
/// <remarks>
/// <para>
/// It is flat, as iOS lays apps out (unlike a Mac): the executable, packs, notices and
/// <c>Info.plist</c> side by side, and the executable finds its packs beside it
/// (<see cref="Player.HomeOf"/>). <c>Info.plist</c> gives its name and version from Player, its
/// bundle identifier, the oldest iOS it runs on, iPhone and iPad, its orientations, whether the
/// status bar shows, and the SDK it was built with. It names an empty launch screen, since without
/// one iOS runs the app at an old iPhone's size with bars around it.
/// </para>
/// <para>
/// The caller signs it afterward: ad hoc for the Simulator (<see cref="IPlayerPublisher.Sign"/>), or
/// for a device with the team's identity, the entitlements its provisioning profile grants and the
/// profile inside (<see cref="IPlayerPublisher.SignForDevice"/>, <see cref="IOSSigning"/>).
/// </para>
/// </remarks>
public static class IOSBundle
{
    /// <summary>The oldest iOS a game built here runs on: every iPhone from the XS and XR; see <c>dotnet/build/Abyss.IOS.targets</c>.</summary>
    public const string MinimumSystem = "18.0";

    /// <summary>
    /// The folder beside the executable a build makes ready what the app carries of its packages'
    /// Swift in: the frameworks it uses, in <c>Frameworks</c>, and Swift packages' resource bundles;
    /// see <c>dotnet/build/AbyssBuildSwift.cs</c>.
    /// </summary>
    public const string EmbedFolder = "ios-embed";

    /// <summary>The folder of an app the frameworks it carries are in, which iOS looks in for what <c>@rpath</c> names.</summary>
    public const string FrameworksFolder = "Frameworks";

    /// <summary>
    /// Makes <c>name.app</c> in <paramref name="folder"/> of what a build put there - the executable
    /// called <paramref name="name"/>, the packs and the notices, each moved into it - with its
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

        // What it carries of its packages' Swift: frameworks, and resource bundles at its top.
        string embed = Path.Combine(folder, EmbedFolder);
        if (Directory.Exists(embed))
        {
            foreach (string carried in Directory.EnumerateDirectories(embed))
            {
                Directory.Move(carried, Path.Combine(app, Path.GetFileName(carried)));
            }

            Directory.Delete(embed, recursive: true);
        }

        File.WriteAllText(Path.Combine(app, "Info.plist"), InfoPlist(ios, player, name), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(app, "PkgInfo"), "APPL????");
        File.WriteAllText(Path.Combine(app, PrivacyManifestName), PrivacyManifest, new UTF8Encoding(false));

        // For a device, the profile that lets it run there, where iOS looks for it.
        if (ios.Signed is { } signed)
        {
            File.Copy(signed.Profile.Path, Path.Combine(app, ProfileName));
        }

        return app;
    }

    /// <summary>
    /// Archives an app for App Store Connect as Xcode archives one, in <paramref name="folder"/>:
    /// <c>name.xcarchive</c>, the app moved into its <c>Products/Applications</c>, and its
    /// <c>Info.plist</c> saying what it holds, which <c>xcodebuild -exportArchive</c> reads; an
    /// archive there before goes first. Says where it is.
    /// </summary>
    /// <param name="folder">Where the archive goes.</param>
    /// <param name="app">The app, its whole path, which is moved.</param>
    /// <param name="name">What the game is called, and the archive.</param>
    /// <param name="ios">The app, its bundle identifier, build number and team.</param>
    /// <param name="player">The game's Player, which the archive says its version from.</param>
    /// <exception cref="IOException">It could not be written, or the app moved.</exception>
    public static string Archive(string folder, string app, string name, IOSChoice ios, PlayerSettings player)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(ios);
        ArgumentNullException.ThrowIfNull(player);

        string archive = Path.Combine(folder, name + ".xcarchive");
        if (Directory.Exists(archive))
        {
            Directory.Delete(archive, recursive: true);
        }

        string applications = Path.Combine(archive, "Products", "Applications");
        Directory.CreateDirectory(applications);
        string appName = Path.GetFileName(app);
        Directory.Move(app, Path.Combine(applications, appName));

        string version = string.Join('.', player.FileVersion.Take(3));
        string build = ios.BuildNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string Escaped(string text) => SecurityElement.Escape(text) ?? string.Empty;
        File.WriteAllText(Path.Combine(archive, "Info.plist"), $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            	<key>ApplicationProperties</key>
            	<dict>
            		<key>ApplicationPath</key>
            		<string>Applications/{Escaped(appName)}</string>
            		<key>Architectures</key>
            		<array>
            			<string>arm64</string>
            		</array>
            		<key>CFBundleIdentifier</key>
            		<string>{Escaped(ios.BundleIdentifier)}</string>
            		<key>CFBundleShortVersionString</key>
            		<string>{version}</string>
            		<key>CFBundleVersion</key>
            		<string>{build}</string>
            		<key>Team</key>
            		<string>{Escaped(ios.Team ?? string.Empty)}</string>
            	</dict>
            	<key>ArchiveVersion</key>
            	<integer>2</integer>
            	<key>CreationDate</key>
            	<date>{DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)}</date>
            	<key>Name</key>
            	<string>{Escaped(name)}</string>
            	<key>SchemeName</key>
            	<string>{Escaped(name)}</string>
            </dict>
            </plist>

            """.ReplaceLineEndings("\n"), new UTF8Encoding(false));
        return archive;
    }

    /// <summary>
    /// The export options <c>xcodebuild -exportArchive</c> is given for App Store Connect: the App
    /// Store's method, signed automatically for the app's team, so Xcode signs it with the team's
    /// Apple Distribution certificate and an App Store profile it makes where there is none; the app
    /// written as an <c>.ipa</c>, or, <paramref name="upload"/>, sent to App Store Connect.
    /// </summary>
    public static string ExportOptions(IOSChoice ios, bool upload)
    {
        ArgumentNullException.ThrowIfNull(ios);

        // A raw string's lines end as its file's do, which a Windows checkout makes \r\n.
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            	<key>destination</key>
            	<string>{(upload ? "upload" : "export")}</string>
            	<key>manageAppVersionAndBuildNumber</key>
            	<false/>
            	<key>method</key>
            	<string>app-store-connect</string>
            	<key>signingStyle</key>
            	<string>automatic</string>
            	<key>teamID</key>
            	<string>{SecurityElement.Escape(ios.Team ?? string.Empty)}</string>
            	<key>uploadSymbols</key>
            	<false/>
            </dict>
            </plist>

            """.ReplaceLineEndings("\n");
    }

    /// <summary>What an app carries its privacy manifest as, beside its <c>Info.plist</c>.</summary>
    public const string PrivacyManifestName = "PrivacyInfo.xcprivacy";

    /// <summary>
    /// The privacy manifest every app carries: no tracking and no data collected by the engine, and
    /// the "required reason" APIs it calls with its reasons, which App Store Connect refuses an
    /// upload without (ITMS-91053). The system's boot time, read by every clock a frame is timed with
    /// (Rust's <c>Instant</c>, <c>mach_absolute_time</c>), to time what happens in the app (35F9.1);
    /// and files' timestamps and sizes, read of the app's own packs and the player's preferences in
    /// its container (C617.1).
    /// </summary>
    /// <remarks>A raw string's lines end as its file's do, which a Windows checkout makes \r\n.</remarks>
    public static string PrivacyManifest { get; } = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
        	<key>NSPrivacyAccessedAPITypes</key>
        	<array>
        		<dict>
        			<key>NSPrivacyAccessedAPIType</key>
        			<string>NSPrivacyAccessedAPICategorySystemBootTime</string>
        			<key>NSPrivacyAccessedAPITypeReasons</key>
        			<array>
        				<string>35F9.1</string>
        			</array>
        		</dict>
        		<dict>
        			<key>NSPrivacyAccessedAPIType</key>
        			<string>NSPrivacyAccessedAPICategoryFileTimestamp</string>
        			<key>NSPrivacyAccessedAPITypeReasons</key>
        			<array>
        				<string>C617.1</string>
        			</array>
        		</dict>
        	</array>
        	<key>NSPrivacyCollectedDataTypes</key>
        	<array/>
        	<key>NSPrivacyTracking</key>
        	<false/>
        	<key>NSPrivacyTrackingDomains</key>
        	<array/>
        </dict>
        </plist>

        """.ReplaceLineEndings("\n");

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
    /// files, for an iPhone and an iPad; or a Mac app's icon's name. A key the app's says already is
    /// left as it is.
    /// </summary>
    /// <param name="app">The folder the app's <c>Info.plist</c> is in: an iOS app itself, a Mac app's <c>Contents</c>.</param>
    /// <param name="partial">The partial <c>Info.plist</c>, its whole path.</param>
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

        if (ios.Toolchain is { } toolchain)
        {
            Entry("BuildMachineOSBuild", toolchain.MachineBuild);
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
        Entry("CFBundleVersion", ios.BuildNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // What built it, as Xcode says it, which App Store Connect reads to take it or not.
        if (ios.Toolchain is { } built)
        {
            Entry("DTCompiler", "com.apple.compilers.llvm.clang.1_0");
            Entry("DTPlatformBuild", built.SdkBuild);
        }

        Entry("DTPlatformName", ios.SdkName);
        Entry("DTPlatformVersion", ios.Tools.Sdk);
        if (ios.Toolchain is { } sdk)
        {
            Entry("DTSDKBuild", sdk.SdkBuild);
        }

        Entry("DTSDKName", ios.SdkName + ios.Tools.Sdk);
        if (ios.Toolchain is { } xcode)
        {
            Entry("DTXcode", xcode.Xcode);
            Entry("DTXcodeBuild", xcode.XcodeBuild);
        }

        // No encryption but Apple's own, HTTPS's, which is exempt: TestFlight and App Store Connect
        // ask it of each build where an app does not say.
        Flag("ITSAppUsesNonExemptEncryption", false);
        Flag("LSRequiresIPhoneOS", true);
        Entry("MinimumOSVersion", MinimumSystem);
        if (player.CopyrightFor(DateTime.Now.Year) is { Length: > 0 } copyright)
        {
            Entry("NSHumanReadableCopyright", copyright);
        }

        // iOS blocks a game's traffic to the machines of the player's own network - hosting, or
        // joining one by its address there - until the player allows it, which it asks with this
        // reason, at the first such datagram. A game that never plays over a network is never asked.
        Entry("NSLocalNetworkUsageDescription", "To play with other players on this network.");

        // UIKit's scene life cycle, which an app built with the iOS 27 SDK launches only with: one
        // scene, of no delegate of its own, which winit attaches its window to
        // (rust/patches/winit, src/platform_impl/ios/window.rs).
        plist.Append("""
            	<key>UIApplicationSceneManifest</key>
            	<dict>
            		<key>UIApplicationSupportsMultipleScenes</key>
            		<false/>
            		<key>UISceneConfigurations</key>
            		<dict>
            			<key>UIWindowSceneSessionRoleApplication</key>
            			<array>
            				<dict>
            					<key>UISceneConfigurationName</key>
            					<string>Default Configuration</string>
            				</dict>
            			</array>
            		</dict>
            	</dict>

            """);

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
        // Its raw strings' lines end as this file's do, which a Windows checkout makes \r\n.
        return plist.ToString().ReplaceLineEndings("\n");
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
