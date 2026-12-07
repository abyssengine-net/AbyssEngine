using System.Xml.Linq;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a game's packages add to its iOS app from their <c>ios</c> folders: keys of its
/// <c>Info.plist</c> and its privacy manifest, merged into the app's, and the entitlements it is
/// signed with; a key given two values stops the build, naming both.
/// </summary>
public sealed class IOSPackagePlistsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-ios-plists-{Guid.NewGuid():N}");

    public IOSPackagePlistsTests() => Directory.CreateDirectory(Path.Combine(_folder, "Orbit.app"));

    private string App => Path.Combine(_folder, "Orbit.app");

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
    /// Two packages' Info.plist keys join the engine's: a key added, two dictionaries merged, and two
    /// arrays joined, an item both have kept once, as two ad networks' SKAdNetwork ids are; a value the
    /// same as the engine's is no problem; the plist written as Xcode writes one, which codesign reads.
    /// A privacy manifest no package gives to is left as it was.
    /// </summary>
    [Fact]
    public void PackagesInfoPlistKeysJoinTheApps()
    {
        AppHas();
        InstalledPackage ads = Package("acme.ads", IOSPackagePlists.InfoPlist, """
            <key>GADApplicationIdentifier</key><string>ca-app-pub-3940256099942544~1458002511</string>
            <key>SKAdNetworkItems</key>
            <array>
              <dict><key>SKAdNetworkIdentifier</key><string>cstr6suwn9.skadnetwork</string></dict>
              <dict><key>SKAdNetworkIdentifier</key><string>4fzdc2evr5.skadnetwork</string></dict>
            </array>
            <key>NSAppTransportSecurity</key><dict><key>NSAllowsArbitraryLoadsForMedia</key><true/></dict>
            """);
        InstalledPackage more = Package("acme.more", IOSPackagePlists.InfoPlist, """
            <key>SKAdNetworkItems</key>
            <array>
              <dict><key>SKAdNetworkIdentifier</key><string>4fzdc2evr5.skadnetwork</string></dict>
              <dict><key>SKAdNetworkIdentifier</key><string>2fnua5tdw4.skadnetwork</string></dict>
            </array>
            <key>NSAppTransportSecurity</key><dict><key>NSAllowsArbitraryLoadsInWebContent</key><true/></dict>
            <key>UIRequiresFullScreen</key><true/>
            """);

        Assert.Empty(IOSPackagePlists.AddTo(App, [ads, more], SettingsPlaceholders.None));

        string written = File.ReadAllText(Path.Combine(App, "Info.plist"));
        Assert.DoesNotContain(" />", written, StringComparison.Ordinal);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist", written, StringComparison.Ordinal);
        XElement dict = XDocument.Parse(written).Root!.Element("dict")!;
        Assert.Equal(
            ["CFBundleIdentifier", "UIRequiresFullScreen", "GADApplicationIdentifier", "SKAdNetworkItems", "NSAppTransportSecurity"],
            dict.Elements("key").Select(key => key.Value));
        Assert.Equal("net.abyssengine.orbit", Value(dict, "CFBundleIdentifier").Value);
        Assert.Equal(
            ["cstr6suwn9.skadnetwork", "4fzdc2evr5.skadnetwork", "2fnua5tdw4.skadnetwork"],
            Value(dict, "SKAdNetworkItems").Elements("dict").Select(item => Value(item, "SKAdNetworkIdentifier").Value));
        Assert.Equal(
            ["NSAllowsArbitraryLoadsForMedia", "NSAllowsArbitraryLoadsInWebContent"],
            Value(dict, "NSAppTransportSecurity").Elements("key").Select(key => key.Value));
        Assert.Equal(IOSBundle.PrivacyManifest, File.ReadAllText(Path.Combine(App, IOSPackagePlists.PrivacyManifest)));
    }

    /// <summary>
    /// A key two packages give other values, or a package a value other than the engine's, stops the
    /// build with both named, and the app's plist is not written; so does a package's plist that is
    /// none.
    /// </summary>
    [Fact]
    public void AKeyGivenTwoValuesStopsTheBuildNamingBoth()
    {
        AppHas();
        string before = File.ReadAllText(Path.Combine(App, "Info.plist"));
        InstalledPackage ads = Package("acme.ads", IOSPackagePlists.InfoPlist, """
            <key>GADApplicationIdentifier</key><string>ca-app-pub-1~1</string>
            <key>UIRequiresFullScreen</key><false/>
            """);
        InstalledPackage more = Package("acme.more", IOSPackagePlists.InfoPlist, "<key>GADApplicationIdentifier</key><string>ca-app-pub-2~2</string>");
        InstalledPackage broken = Package("acme.broken", IOSPackagePlists.InfoPlist, "<key>Unclosed</key><string>");

        IReadOnlyList<string> problems = IOSPackagePlists.AddTo(App, [ads, more, broken], SettingsPlaceholders.None);

        Assert.Equal(3, problems.Count);
        Assert.StartsWith("acme.broken's ios/Info.plist could not be read", problems[0], StringComparison.Ordinal);
        Assert.Contains("acme.ads's Info.plist gives UIRequiresFullScreen as <false/>, where the engine writes <true/>", problems[1], StringComparison.Ordinal);
        Assert.Contains("acme.more's Info.plist gives GADApplicationIdentifier as <string>ca-app-pub-2~2</string>, where acme.ads's is <string>ca-app-pub-1~1</string>", problems[2], StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(Path.Combine(App, "Info.plist")));
    }

    /// <summary>
    /// Packages' privacy manifests join the engine's by the type of each API and of each kind of data:
    /// an API the engine declares gains a package's reasons, a new one is added, and the data two
    /// packages collect is one entry with every purpose; tracking, or data linked to the player, by
    /// any is the app's.
    /// </summary>
    [Fact]
    public void PrivacyManifestsJoinByTheTypeOfEachAPIAndData()
    {
        AppHas();
        InstalledPackage ads = Package("acme.ads", IOSPackagePlists.PrivacyManifest, """
            <key>NSPrivacyAccessedAPITypes</key>
            <array>
              <dict>
                <key>NSPrivacyAccessedAPIType</key><string>NSPrivacyAccessedAPICategoryFileTimestamp</string>
                <key>NSPrivacyAccessedAPITypeReasons</key><array><string>3B52.1</string></array>
              </dict>
              <dict>
                <key>NSPrivacyAccessedAPIType</key><string>NSPrivacyAccessedAPICategoryUserDefaults</string>
                <key>NSPrivacyAccessedAPITypeReasons</key><array><string>CA92.1</string></array>
              </dict>
            </array>
            <key>NSPrivacyTracking</key><true/>
            <key>NSPrivacyTrackingDomains</key><array><string>ads.example.com</string></array>
            <key>NSPrivacyCollectedDataTypes</key>
            <array>
              <dict>
                <key>NSPrivacyCollectedDataType</key><string>NSPrivacyCollectedDataTypeDeviceID</string>
                <key>NSPrivacyCollectedDataTypeLinked</key><false/>
                <key>NSPrivacyCollectedDataTypeTracking</key><true/>
                <key>NSPrivacyCollectedDataTypePurposes</key><array><string>NSPrivacyCollectedDataTypePurposeThirdPartyAdvertising</string></array>
              </dict>
            </array>
            """);
        InstalledPackage stats = Package("acme.stats", IOSPackagePlists.PrivacyManifest, """
            <key>NSPrivacyTracking</key><false/>
            <key>NSPrivacyCollectedDataTypes</key>
            <array>
              <dict>
                <key>NSPrivacyCollectedDataType</key><string>NSPrivacyCollectedDataTypeDeviceID</string>
                <key>NSPrivacyCollectedDataTypeLinked</key><true/>
                <key>NSPrivacyCollectedDataTypeTracking</key><false/>
                <key>NSPrivacyCollectedDataTypePurposes</key><array><string>NSPrivacyCollectedDataTypePurposeAnalytics</string></array>
              </dict>
            </array>
            """);

        Assert.Empty(IOSPackagePlists.AddTo(App, [ads, stats], SettingsPlaceholders.None));

        XElement dict = XDocument.Parse(File.ReadAllText(Path.Combine(App, IOSPackagePlists.PrivacyManifest))).Root!.Element("dict")!;
        Assert.Equal(
            [
                ("NSPrivacyAccessedAPICategorySystemBootTime", "35F9.1"),
                ("NSPrivacyAccessedAPICategoryFileTimestamp", "C617.1 3B52.1"),
                ("NSPrivacyAccessedAPICategoryUserDefaults", "CA92.1"),
            ],
            Value(dict, "NSPrivacyAccessedAPITypes").Elements("dict").Select(api => (
                Value(api, "NSPrivacyAccessedAPIType").Value,
                string.Join(" ", Value(api, "NSPrivacyAccessedAPITypeReasons").Elements().Select(reason => reason.Value)))));
        Assert.Equal("true", Value(dict, "NSPrivacyTracking").Name.LocalName);
        Assert.Equal(["ads.example.com"], Value(dict, "NSPrivacyTrackingDomains").Elements().Select(domain => domain.Value));
        XElement data = Assert.Single(Value(dict, "NSPrivacyCollectedDataTypes").Elements("dict"));
        Assert.Equal(
            ("true", "true", "NSPrivacyCollectedDataTypePurposeThirdPartyAdvertising NSPrivacyCollectedDataTypePurposeAnalytics"),
            (Value(data, "NSPrivacyCollectedDataTypeLinked").Name.LocalName, Value(data, "NSPrivacyCollectedDataTypeTracking").Name.LocalName,
                string.Join(" ", Value(data, "NSPrivacyCollectedDataTypePurposes").Elements().Select(purpose => purpose.Value))));
    }

    /// <summary>
    /// Packages' entitlements are merged into what the app asks to be signed with, a list two give
    /// joined; one the signature has of its own, from the profile, is refused.
    /// </summary>
    [Fact]
    public void PackagesEntitlementsAreAskedForTogether()
    {
        InstalledPackage push = Package("acme.push", IOSPackagePlists.Entitlements, """
            <key>aps-environment</key><string>development</string>
            <key>com.apple.developer.associated-domains</key><array><string>applinks:example.com</string></array>
            """);
        InstalledPackage links = Package("acme.links", IOSPackagePlists.Entitlements, """
            <key>com.apple.developer.associated-domains</key><array><string>applinks:example.com</string><string>webcredentials:example.com</string></array>
            <key>get-task-allow</key><true/>
            """);

        List<string> problems = [];
        XElement asked = IOSPackagePlists.EntitlementsOf([push, links], SettingsPlaceholders.None, problems);

        Assert.Equal(["aps-environment", "com.apple.developer.associated-domains", "get-task-allow"], asked.Elements("key").Select(key => key.Value));
        Assert.Equal(["applinks:example.com", "webcredentials:example.com"], Value(asked, "com.apple.developer.associated-domains").Elements().Select(domain => domain.Value));
        Assert.Equal(["acme.links's entitlements give get-task-allow, which the signature has of its own, from the profile: leave it out"], problems);
        Assert.Empty(IOSPackagePlists.EntitlementsOf([], SettingsPlaceholders.None, problems).Elements());
    }

    /// <summary>
    /// A value of a package's Info.plist or entitlements may name the game's own settings,
    /// <c>$(settings:ads.IOSAppId)</c>: filled with what the project's file says, or what a member
    /// starts as where the file does not say - text, a number, a yes or no, a member of a class the
    /// settings hold - before it is merged, so each game gives one package its own app id.
    /// </summary>
    [Fact]
    public void AValueNamesTheGamesOwnSettings()
    {
        AppHas();
        Directory.CreateDirectory(Path.Combine(_folder, "settings"));
        File.WriteAllText(Path.Combine(_folder, "settings", "ads.json"), """{"abyssSettings": 1, "fields": {"IOSAppId": "ca-app-pub-1~2", "Delay": 4}}""");
        var settings = new SettingsPlaceholders(_folder, [AdSettings()]);
        InstalledPackage ads = Package("acme.ads", IOSPackagePlists.InfoPlist, """
            <key>GADApplicationIdentifier</key><string>$(settings:ads.IOSAppId)</string>
            <key>GADDelay</key><integer>$(settings:ads.Delay)</integer>
            <key>GADNamed</key><array><string>$(settings:ads.Test) at $(settings:ads.Links.Domain)</string></array>
            """);
        InstalledPackage links = Package("acme.links", IOSPackagePlists.Entitlements, """
            <key>com.apple.developer.associated-domains</key><array><string>applinks:$(settings:ads.Links.Domain)</string></array>
            """);

        Assert.Empty(IOSPackagePlists.AddTo(App, [ads], settings));
        List<string> problems = [];
        XElement asked = IOSPackagePlists.EntitlementsOf([links], settings, problems);

        Assert.Empty(problems);
        XElement dict = XDocument.Parse(File.ReadAllText(Path.Combine(App, "Info.plist"))).Root!.Element("dict")!;
        Assert.Equal("ca-app-pub-1~2", Value(dict, "GADApplicationIdentifier").Value);
        Assert.Equal("4", Value(dict, "GADDelay").Value);
        Assert.Equal("false at example.com", Value(dict, "GADNamed").Elements().Single().Value);
        Assert.Equal("applinks:example.com", Value(asked, "com.apple.developer.associated-domains").Elements().Single().Value);
    }

    /// <summary>
    /// Settings a package's plist names with no value stop the build, each named with why, and the
    /// app's plist is not written: a member not set, settings no code declares, a member they lack, a
    /// list, settings of fixed-size fields, and a placeholder that names no member or does not end.
    /// </summary>
    [Fact]
    public void SettingsNamedWithNoValueStopTheBuild()
    {
        AppHas();
        string before = File.ReadAllText(Path.Combine(App, "Info.plist"));
        var physics = new SettingsType("Physics 2D", "physics-2d", "Acme.Physics2D", [], [], []);
        var settings = new SettingsPlaceholders(_folder, [AdSettings(), physics]);
        InstalledPackage ads = Package("acme.ads", IOSPackagePlists.InfoPlist, """
            <key>A</key><string>$(settings:ads.IOSAppId)</string>
            <key>B</key><string>$(settings:shop.Name)</string>
            <key>C</key><string>$(settings:ads.Name)</string>
            <key>D</key><string>$(settings:ads.Ids)</string>
            <key>E</key><string>$(settings:physics-2d.Gravity)</string>
            <key>F</key><string>$(settings:ads)</string>
            <key>G</key><string>$(settings:ads.IOSAppId</string>
            """);

        IReadOnlyList<string> problems = IOSPackagePlists.AddTo(App, [ads], settings);

        Assert.Equal(
            [
                "acme.ads's ios/Info.plist names $(settings:ads.IOSAppId), and IOSAppId of Ads is not set: give it in Project Settings > Ads",
                "acme.ads's ios/Info.plist names $(settings:shop.Name), and no settings of the game or its packages are kept in settings/shop.json",
                "acme.ads's ios/Info.plist names $(settings:ads.Name), and Ads have no member Name",
                "acme.ads's ios/Info.plist names $(settings:ads.Ids), and Ids of Ads is a list or a class, not text, a number or a yes or no",
                "acme.ads's ios/Info.plist names $(settings:physics-2d.Gravity), and Physics 2D are settings of fixed-size fields, which a package's file cannot name: it names a member of settings that are a class",
                "acme.ads's ios/Info.plist names $(settings:ads), which is not the settings' file and a member of them: $(settings:ads.IOSAppId) names the member IOSAppId of the settings kept in settings/ads.json",
                "acme.ads's ios/Info.plist has $(settings: with no ) to end it: $(settings:ads.IOSAppId) names the member IOSAppId of the settings kept in settings/ads.json",
            ],
            problems);
        Assert.Equal(before, File.ReadAllText(Path.Combine(App, "Info.plist")));
    }

    /// <summary>
    /// Where a package names a class of its Swift to be handed the app's delegate callbacks, the app's
    /// scene configuration names the engine's scene delegate, which hands them on, whether any package
    /// adds to the Info.plist or not; with none, the Info.plist is left as the engine wrote it.
    /// </summary>
    [Fact]
    public void APackagesDelegateGivesTheSceneTheEngines()
    {
        string info = Path.Combine(App, "Info.plist");
        File.WriteAllText(info, """
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0">
            <dict>
            	<key>UIApplicationSceneManifest</key>
            	<dict>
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
            </dict>
            </plist>
            """);
        string before = File.ReadAllText(info);
        InstalledPackage push = Package("acme.push", IOSPackagePlists.Entitlements, "<key>aps-environment</key><string>development</string>");

        Assert.Empty(IOSPackagePlists.AddTo(App, [push], SettingsPlaceholders.None));
        Assert.Equal(before, File.ReadAllText(info));

        File.WriteAllText(Path.Combine(push.Folder, PackageManifest.FileName), """{"abyssPackage": 1, "id": "acme.push", "version": "1.0.0", "ios": {"delegate": "PushDelegate"}}""");
        Assert.Empty(IOSPackagePlists.AddTo(App, [push], SettingsPlaceholders.None));

        XElement dict = XDocument.Parse(File.ReadAllText(info)).Root!.Element("dict")!;
        XElement configuration = Value(Value(Value(dict, "UIApplicationSceneManifest"), "UISceneConfigurations"), "UIWindowSceneSessionRoleApplication").Elements("dict").Single();
        Assert.Equal(("Default Configuration", IOSPackagePlists.SceneDelegate), (Value(configuration, "UISceneConfigurationName").Value, Value(configuration, "UISceneDelegateClassName").Value));
        Assert.Equal("AbyssSceneDelegate", IOSPackagePlists.SceneDelegate);
    }

    /// <summary>An ads package's settings, a class's: <c>settings/ads.json</c>, an app id not set, a number, a yes or no, a list and a class of its own.</summary>
    private static SettingsType AdSettings()
    {
        var links = new SettingsShape("Acme.Ads.Links", [new SettingsMember("Domain", SettingsValueKind.Text, IsList: false, Nullable: false)]);
        var shape = new SettingsShape("Acme.Ads.AdSettings",
            [
                new SettingsMember("IOSAppId", SettingsValueKind.Text, IsList: false, Nullable: false),
                new SettingsMember("Delay", SettingsValueKind.Int, IsList: false, Nullable: false),
                new SettingsMember("Test", SettingsValueKind.Bool, IsList: false, Nullable: false),
                new SettingsMember("Ids", SettingsValueKind.Text, IsList: true, Nullable: false),
                new SettingsMember("Links", SettingsValueKind.Object, IsList: false, Nullable: false) { Object = links },
            ])
        {
            Start = """{"IOSAppId": "", "Delay": 3, "Test": false, "Ids": ["one"], "Links": {"Domain": "example.com"}}""",
        };
        return new SettingsType("Ads", "ads", "Acme.Ads.AdSettings", [], [], []) { Shape = shape };
    }

    /// <summary>The app's Info.plist and privacy manifest as the engine writes them, in part.</summary>
    private void AppHas()
    {
        File.WriteAllText(Path.Combine(App, "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            	<key>CFBundleIdentifier</key>
            	<string>net.abyssengine.orbit</string>
            	<key>UIRequiresFullScreen</key>
            	<true/>
            </dict>
            </plist>
            """);
        File.WriteAllText(Path.Combine(App, IOSPackagePlists.PrivacyManifest), IOSBundle.PrivacyManifest);
    }

    /// <summary>A package <paramref name="id"/> whose <c>ios/<paramref name="file"/></c> is a plist of the dictionary <paramref name="dict"/>.</summary>
    private InstalledPackage Package(string id, string file, string dict)
    {
        string folder = Path.Combine(_folder, "packages", id);
        Directory.CreateDirectory(Path.Combine(folder, "ios"));
        File.WriteAllText(Path.Combine(folder, PackageManifest.FileName), $$"""{"abyssPackage": 1, "id": "{{id}}", "displayName": "{{id}}", "version": "1.0.0", "engine": "^0.13.0"}""");
        File.WriteAllText(Path.Combine(folder, "ios", file), $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
            {dict}
            </dict>
            </plist>
            """);
        return new InstalledPackage(folder, PackageManifest.Read(folder));
    }

    private static XElement Value(XElement dict, string key) =>
        dict.Elements("key").Single(each => each.Value == key).ElementsAfterSelf().First();
}
