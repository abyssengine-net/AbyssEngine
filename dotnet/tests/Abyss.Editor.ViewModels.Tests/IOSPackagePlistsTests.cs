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

        Assert.Empty(IOSPackagePlists.AddTo(App, [ads, more]));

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

        IReadOnlyList<string> problems = IOSPackagePlists.AddTo(App, [ads, more, broken]);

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

        Assert.Empty(IOSPackagePlists.AddTo(App, [ads, stats]));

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
        XElement asked = IOSPackagePlists.EntitlementsOf([push, links], problems);

        Assert.Equal(["aps-environment", "com.apple.developer.associated-domains", "get-task-allow"], asked.Elements("key").Select(key => key.Value));
        Assert.Equal(["applinks:example.com", "webcredentials:example.com"], Value(asked, "com.apple.developer.associated-domains").Elements().Select(domain => domain.Value));
        Assert.Equal(["acme.links's entitlements give get-task-allow, which the signature has of its own, from the profile: leave it out"], problems);
        Assert.Empty(IOSPackagePlists.EntitlementsOf([], problems).Elements());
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
