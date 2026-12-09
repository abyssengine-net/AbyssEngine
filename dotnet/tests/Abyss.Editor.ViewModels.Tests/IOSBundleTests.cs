using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game built for iOS made an app: what the build put in a plain folder moved into it as iOS lays
/// one out, flat, and its <c>Info.plist</c> saying what it is.
/// </summary>
public sealed class IOSBundleTests : IDisposable
{
    private const string Identifier = "net.abyssengine.orbit";

    private static readonly IOSChoice Simulator = new(new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1"), Simulator: true, Identifier, ScreenOrientation.Landscape, StatusBarHidden: true);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-ios-bundle-{Guid.NewGuid():N}");

    public IOSBundleTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The executable, the packs and the notices side by side in the app, with <c>Info.plist</c> and
    /// <c>PkgInfo</c>, and what the build made ready of its packages' Swift - frameworks in
    /// <c>Frameworks</c>, resource bundles at the top; nothing is left beside the app, and an app made
    /// before is made again in its place. With no executable there is no app to make.
    /// </summary>
    [Fact]
    public void WhatWasBuiltIsMovedIntoTheAppFlatAsIOSLaysOneOut()
    {
        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        File.WriteAllText(Path.Combine(_folder, Pack.Main), "a pack");
        File.WriteAllText(Path.Combine(_folder, "levels.abypack"), "a pack of a group");
        File.WriteAllText(Path.Combine(_folder, ThirdPartyNotices.FileName), "licenses");
        Directory.CreateDirectory(Path.Combine(_folder, "Orbit.app"));
        File.WriteAllText(Path.Combine(_folder, "Orbit.app", "stale"), "from before");
        string embed = Path.Combine(_folder, IOSBundle.EmbedFolder);
        Directory.CreateDirectory(Path.Combine(embed, IOSBundle.FrameworksFolder, "GoogleMobileAds.framework"));
        File.WriteAllText(Path.Combine(embed, IOSBundle.FrameworksFolder, "GoogleMobileAds.framework", "PrivacyInfo.xcprivacy"), "its privacy");
        Directory.CreateDirectory(Path.Combine(embed, "Acme_Ads.bundle"));

        string app = IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings { Product = "Orbit" });

        Assert.Equal(Path.Combine(_folder, "Orbit.app"), app);
        Assert.Equal(
            ["Info.plist", "Orbit", "PkgInfo", "PrivacyInfo.xcprivacy", ThirdPartyNotices.FileName, Pack.Main, "levels.abypack"],
            Directory.EnumerateFiles(app).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(["Acme_Ads.bundle", IOSBundle.FrameworksFolder], Directory.EnumerateDirectories(app).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("its privacy", File.ReadAllText(Path.Combine(app, IOSBundle.FrameworksFolder, "GoogleMobileAds.framework", "PrivacyInfo.xcprivacy")));
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(_folder).Select(Path.GetFileName));
        Assert.True(IOSBundle.IsApp(app));
        System.Xml.Linq.XElement privacy = System.Xml.Linq.XDocument.Parse(File.ReadAllText(Path.Combine(app, IOSBundle.PrivacyManifestName))).Root!.Element("dict")!;
        Assert.Equal(["NSPrivacyAccessedAPITypes", "NSPrivacyCollectedDataTypes", "NSPrivacyTracking", "NSPrivacyTrackingDomains"], privacy.Elements("key").Select(key => key.Value));
        Assert.Equal(["35F9.1", "C617.1"], privacy.Descendants("string").Where(reason => reason.Value.Contains('.', StringComparison.Ordinal)).Select(reason => reason.Value));
        Assert.DoesNotContain('\r', File.ReadAllText(Path.Combine(app, IOSBundle.PrivacyManifestName)));
        Assert.DoesNotContain('\r', File.ReadAllText(Path.Combine(app, "Info.plist")));

        Assert.Throws<IOException>(() => IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings()));
    }

    /// <summary>
    /// <c>Info.plist</c> names the app as Player does, its version three numbers and its build number,
    /// the bundle identifier it was given, iPhone and iPad, iOS 18 the oldest, a launch screen, the
    /// Simulator's SDK it was built with, no encryption of its own, UIKit's scene life cycle, and the
    /// status bar and the orientations Player chose; and what Xcode and Mac built it, where that was
    /// read, as Xcode says it.
    /// </summary>
    [Fact]
    public void TheInfoPlistSaysWhatTheAppIs()
    {
        var player = new PlayerSettings { Product = "Orbit & Moons", Version = "1.2.3", Company = "Null Software" };
        string plist = IOSBundle.InfoPlist(Simulator, player, "Orbit");

        Assert.Contains("<key>CFBundleDisplayName</key>\n\t<string>Orbit &amp; Moons</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleExecutable</key>\n\t<string>Orbit</string>", plist, StringComparison.Ordinal);
        Assert.Contains($"<key>CFBundleIdentifier</key>\n\t<string>{Identifier}</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleShortVersionString</key>\n\t<string>1.2.3</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleSupportedPlatforms</key>\n\t<array>\n\t\t<string>iPhoneSimulator</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>DTSDKName</key>\n\t<string>iphonesimulator26.1</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>MinimumOSVersion</key>\n\t<string>18.0</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>UIDeviceFamily</key>\n\t<array>\n\t\t<integer>1</integer>\n\t\t<integer>2</integer>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>UILaunchScreen</key>\n\t<dict/>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>UIStatusBarHidden</key>\n\t<true/>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>UISupportedInterfaceOrientations</key>\n\t<array>\n\t\t<string>UIInterfaceOrientationLandscapeLeft</string>\n\t\t<string>UIInterfaceOrientationLandscapeRight</string>\n\t</array>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>© ", plist, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleVersion</key>\n\t<string>1</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>ITSAppUsesNonExemptEncryption</key>\n\t<false/>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>NSLocalNetworkUsageDescription</key>\n\t<string>To play with other players on this network.</string>", plist, StringComparison.Ordinal);

        // The scene life cycle: one scene of the application's role, no delegate, not several.
        System.Xml.Linq.XElement root = System.Xml.Linq.XDocument.Parse(plist).Root!.Element("dict")!;
        System.Xml.Linq.XElement Under(System.Xml.Linq.XElement dict, string key) => dict.Elements("key").First(each => each.Value == key).ElementsAfterSelf().First();
        System.Xml.Linq.XElement scenes = Under(root, "UIApplicationSceneManifest");
        Assert.Equal("false", Under(scenes, "UIApplicationSupportsMultipleScenes").Name.LocalName);
        System.Xml.Linq.XElement scene = Assert.Single(Under(Under(scenes, "UISceneConfigurations"), "UIWindowSceneSessionRoleApplication").Elements("dict"));
        Assert.Equal(["UISceneConfigurationName"], scene.Elements("key").Select(key => key.Value));
        Assert.Equal("Default Configuration", Under(scene, "UISceneConfigurationName").Value);
        Assert.DoesNotContain("DTXcode", plist, StringComparison.Ordinal);

        string built = IOSBundle.InfoPlist(Simulator with { BuildNumber = 42, Toolchain = new XcodeToolchain("2611", "17B100", "23B77", "25F84") }, player, "Orbit");
        Assert.Contains("<key>CFBundleVersion</key>\n\t<string>42</string>", built, StringComparison.Ordinal);
        System.Xml.Linq.XDocument.Parse(built);
        foreach ((string key, string value) in ((string Key, string Value)[])[("BuildMachineOSBuild", "25F84"), ("DTCompiler", "com.apple.compilers.llvm.clang.1_0"), ("DTPlatformBuild", "23B77"), ("DTSDKBuild", "23B77"), ("DTXcode", "2611"), ("DTXcodeBuild", "17B100")])
        {
            Assert.Contains($"<key>{key}</key>\n\t<string>{value}</string>", built, StringComparison.Ordinal);
        }

        string upright = IOSBundle.InfoPlist(Simulator with { Orientation = ScreenOrientation.Portrait, StatusBarHidden = false }, new PlayerSettings(), "Orbit");
        Assert.Contains("<key>UIStatusBarHidden</key>\n\t<false/>", upright, StringComparison.Ordinal);
        Assert.Contains("<key>UISupportedInterfaceOrientations</key>\n\t<array>\n\t\t<string>UIInterfaceOrientationPortrait</string>\n\t</array>", upright, StringComparison.Ordinal);
        Assert.DoesNotContain("NSHumanReadableCopyright", upright, StringComparison.Ordinal);

        string device = IOSBundle.InfoPlist(Simulator with { Simulator = false }, new PlayerSettings(), "Orbit");
        Assert.Contains("<string>iPhoneOS</string>", device, StringComparison.Ordinal);
        Assert.Contains("<key>DTSDKName</key>\n\t<string>iphoneos26.1</string>", device, StringComparison.Ordinal);
    }

    /// <summary>
    /// On its side either way round; upright, and on an iPad upside down too; or any way: as UIKit
    /// names each.
    /// </summary>
    [Fact]
    public void EachOrientationIsTheWaysUIKitLetsAnAppBeHeld()
    {
        Assert.Equal(["UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight"], IOSBundle.Orientations(ScreenOrientation.Landscape, pad: false));
        Assert.Equal(["UIInterfaceOrientationPortrait"], IOSBundle.Orientations(ScreenOrientation.Portrait, pad: false));
        Assert.Equal(["UIInterfaceOrientationPortrait", "UIInterfaceOrientationPortraitUpsideDown"], IOSBundle.Orientations(ScreenOrientation.Portrait, pad: true));
        Assert.Equal(4, IOSBundle.Orientations(ScreenOrientation.Auto, pad: true).Count);
    }

    /// <summary>
    /// For a device, the app carries the provisioning profile it was signed with as
    /// <c>embedded.mobileprovision</c> and asks for a 64-bit ARM device; its <c>Info.plist</c> says
    /// it is a device's, as a Simulator's says it is not.
    /// </summary>
    [Fact]
    public void ForADeviceTheAppCarriesItsProfile()
    {
        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        string profileFile = Path.Combine(_folder, "team.mobileprovision.in");
        File.WriteAllText(profileFile, "a profile");
        var profile = new ProvisioningProfile(profileFile, "iOS Team Provisioning Profile: *", "5KP73JJQPH", "5KP73JJQPH.*", ["PHONE"], DateTime.MaxValue, [], new System.Xml.Linq.XElement("dict"));
        IOSChoice device = Simulator with { Simulator = false, Team = "5KP73JJQPH", Signed = new IOSSigned(new SigningIdentity(new string('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", "5KP73JJQPH"), profile, "PHONE") };

        string app = IOSBundle.Make(_folder, "Orbit", device, new PlayerSettings());

        Assert.Equal("a profile", File.ReadAllText(Path.Combine(app, IOSBundle.ProfileName)));
        Assert.Contains("<key>UIRequiredDeviceCapabilities</key>\n\t<array>\n\t\t<string>arm64</string>", File.ReadAllText(Path.Combine(app, "Info.plist")), StringComparison.Ordinal);
        Assert.True(IOSBundle.ForDevice(app));

        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        string simulated = IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings());
        Assert.False(IOSBundle.ForDevice(simulated));
        Assert.False(File.Exists(Path.Combine(simulated, IOSBundle.ProfileName)));
        Assert.DoesNotContain("UIRequiredDeviceCapabilities", File.ReadAllText(Path.Combine(simulated, "Info.plist")), StringComparison.Ordinal);
    }

    /// <summary>
    /// For App Store Connect an app is archived as Xcode archives one: moved into the archive's
    /// Products/Applications, the archive's Info.plist saying where it is, its identifier, version,
    /// build number and team; an archive there before goes first. The export options ask Xcode for
    /// the App Store's signing, by the team, automatically, and an .ipa or an upload.
    /// </summary>
    [Fact]
    public void ForAppStoreConnectTheAppIsArchivedAsXcodeArchivesOne()
    {
        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        IOSChoice store = Simulator with { Simulator = false, Team = "5KP73JJQPH", AppStore = true, BuildNumber = 9 };
        string app = IOSBundle.Make(_folder, "Orbit", store, new PlayerSettings { Version = "2.0.1" });
        Directory.CreateDirectory(Path.Combine(_folder, "Orbit.xcarchive", "stale"));

        string archive = IOSBundle.Archive(_folder, app, "Orbit", store, new PlayerSettings { Version = "2.0.1" });

        Assert.Equal(Path.Combine(_folder, "Orbit.xcarchive"), archive);
        Assert.False(Directory.Exists(app));
        Assert.False(Directory.Exists(Path.Combine(archive, "stale")));
        Assert.True(IOSBundle.IsApp(Path.Combine(archive, "Products", "Applications", "Orbit.app")));
        System.Xml.Linq.XElement said = System.Xml.Linq.XDocument.Parse(File.ReadAllText(Path.Combine(archive, "Info.plist"))).Root!.Element("dict")!;
        string? Of(System.Xml.Linq.XElement dict, string key) => dict.Elements("key").FirstOrDefault(each => each.Value == key)?.ElementsAfterSelf().First().Value;
        System.Xml.Linq.XElement properties = said.Elements("key").First(key => key.Value == "ApplicationProperties").ElementsAfterSelf().First();
        Assert.Equal(
            ("Applications/Orbit.app", Identifier, "2.0.1", "9", "5KP73JJQPH"),
            (Of(properties, "ApplicationPath"), Of(properties, "CFBundleIdentifier"), Of(properties, "CFBundleShortVersionString"), Of(properties, "CFBundleVersion"), Of(properties, "Team")));
        Assert.Equal(("2", "Orbit"), (Of(said, "ArchiveVersion"), Of(said, "Name")));
        Assert.DoesNotContain('\r', File.ReadAllText(Path.Combine(archive, "Info.plist")));

        string exporting = IOSBundle.ExportOptions(store, upload: false);
        Assert.Contains("<key>method</key>\n\t<string>app-store-connect</string>", exporting, StringComparison.Ordinal);
        Assert.Contains("<key>signingStyle</key>\n\t<string>automatic</string>", exporting, StringComparison.Ordinal);
        Assert.Contains("<key>teamID</key>\n\t<string>5KP73JJQPH</string>", exporting, StringComparison.Ordinal);
        Assert.Contains("<key>destination</key>\n\t<string>export</string>", exporting, StringComparison.Ordinal);
        Assert.Contains("<key>destination</key>\n\t<string>upload</string>", IOSBundle.ExportOptions(store, upload: true), StringComparison.Ordinal);
        System.Xml.Linq.XDocument.Parse(exporting);
    }

    /// <summary>
    /// An app's icon is compiled from an asset catalog of one app icon set, its one image the icon,
    /// 1024 pixels square for every size, as Xcode makes one; a catalog there before goes first.
    /// </summary>
    [Fact]
    public void TheIconsCatalogIsOneImageForEverySize()
    {
        string stale = Path.Combine(_folder, "Assets.xcassets", "Old.imageset");
        Directory.CreateDirectory(stale);

        string catalog = IOSBundle.IconCatalog(_folder, [1, 2, 3]);

        Assert.Equal(Path.Combine(_folder, "Assets.xcassets"), catalog);
        Assert.False(Directory.Exists(stale));
        string set = Path.Combine(catalog, "AppIcon.appiconset");
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(set, "icon.png")));
        using var contents = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(set, "Contents.json")));
        System.Text.Json.JsonElement image = Assert.Single(contents.RootElement.GetProperty("images").EnumerateArray());
        Assert.Equal(
            ("icon.png", "universal", "ios", "1024x1024"),
            (image.GetProperty("filename").GetString(), image.GetProperty("idiom").GetString(), image.GetProperty("platform").GetString(), image.GetProperty("size").GetString()));
        using var top = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(catalog, "Contents.json")));
        Assert.Equal(1, top.RootElement.GetProperty("info").GetProperty("version").GetInt32());
    }

    /// <summary>
    /// What actool wrote of the icon it compiled is added to the app's <c>Info.plist</c>, which stays
    /// a plist saying all it said; a key the app's says already is not said twice, and a partial one
    /// with nothing in it changes nothing.
    /// </summary>
    [Fact]
    public void WhatActoolSaysOfTheIconIsAddedToTheInfoPlist()
    {
        const string Partial = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            	<key>CFBundleIcons</key>
            	<dict>
            		<key>CFBundlePrimaryIcon</key>
            		<dict>
            			<key>CFBundleIconFiles</key>
            			<array>
            				<string>AppIcon60x60</string>
            			</array>
            			<key>CFBundleIconName</key>
            			<string>AppIcon</string>
            		</dict>
            	</dict>
            	<key>CFBundleIcons~ipad</key>
            	<dict>
            		<key>CFBundlePrimaryIcon</key>
            		<dict>
            			<key>CFBundleIconFiles</key>
            			<array>
            				<string>AppIcon60x60</string>
            				<string>AppIcon76x76</string>
            			</array>
            			<key>CFBundleIconName</key>
            			<string>AppIcon</string>
            		</dict>
            	</dict>
            	<key>CFBundleIdentifier</key>
            	<string>net.other.app</string>
            </dict>
            </plist>
            """;
        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        string app = IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings());
        string partial = Path.Combine(_folder, "partial.plist");
        File.WriteAllText(partial, Partial);

        IOSBundle.AddToInfoPlist(app, partial);

        string plist = File.ReadAllText(Path.Combine(app, "Info.plist"));
        System.Xml.Linq.XElement dict = System.Xml.Linq.XDocument.Parse(plist).Root!.Element("dict")!;
        string[] keys = [.. dict.Elements("key").Select(key => key.Value)];
        Assert.Equal(1, keys.Count(key => key == "CFBundleIcons"));
        Assert.Contains("CFBundleIcons~ipad", keys);
        Assert.Equal(1, keys.Count(key => key == "CFBundleIdentifier"));
        Assert.Equal(Identifier, IOSBundle.Identifier(app));
        Assert.Contains("<string>AppIcon76x76</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>UILaunchScreen</key>\n\t<dict/>", plist, StringComparison.Ordinal);
        Assert.DoesNotContain(" />", plist, StringComparison.Ordinal);

        File.WriteAllText(partial, "<plist version=\"1.0\"><dict/></plist>");
        IOSBundle.AddToInfoPlist(app, partial);
        Assert.Equal(plist, File.ReadAllText(Path.Combine(app, "Info.plist")));
    }

    /// <summary>
    /// An app is started by the bundle identifier it was built with, as its <c>Info.plist</c> says
    /// it; one with no <c>Info.plist</c>, or one that names none or cannot be read, names none.
    /// </summary>
    [Fact]
    public void AnAppIsStartedByTheIdentifierItWasBuiltWith()
    {
        File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
        string app = IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings());

        Assert.Equal(Identifier, IOSBundle.Identifier(app));
        Assert.Null(IOSBundle.Identifier(Path.Combine(_folder, "Nothing.app")));
        File.WriteAllText(Path.Combine(app, "Info.plist"), "<plist version=\"1.0\"><dict><key>CFBundleName</key><string>Orbit</string></dict></plist>");
        Assert.Null(IOSBundle.Identifier(app));
        File.WriteAllText(Path.Combine(app, "Info.plist"), "not a plist");
        Assert.Null(IOSBundle.Identifier(app));
    }

    /// <summary>An iOS app is a <c>.app</c> folder with its <c>Info.plist</c> at its top; a Mac app's is in <c>Contents</c>, and a file is no app.</summary>
    [Fact]
    public void AnIOSAppIsToldFromAMacAppByItsInfoPlist()
    {
        string ios = Path.Combine(_folder, "Phone.app");
        Directory.CreateDirectory(ios);
        File.WriteAllText(Path.Combine(ios, "Info.plist"), "<plist/>");
        string mac = Path.Combine(_folder, "Desk.app");
        Directory.CreateDirectory(Path.Combine(mac, "Contents"));
        File.WriteAllText(Path.Combine(mac, "Contents", "Info.plist"), "<plist/>");

        Assert.True(IOSBundle.IsApp(ios));
        Assert.False(IOSBundle.IsApp(mac));
        Assert.False(IOSBundle.IsApp(Path.Combine(_folder, "Nothing.app")));
        Assert.False(IOSBundle.IsApp(Path.Combine(_folder, "Phone.apk")));
    }
}
