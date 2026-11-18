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
    /// <c>PkgInfo</c>; nothing is left beside the app, and an app made before is made again in its
    /// place. With no executable there is no app to make.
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

        string app = IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings { Product = "Orbit" });

        Assert.Equal(Path.Combine(_folder, "Orbit.app"), app);
        Assert.Equal(
            ["Info.plist", "Orbit", "PkgInfo", ThirdPartyNotices.FileName, Pack.Main, "levels.abypack"],
            Directory.EnumerateFiles(app).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.EnumerateDirectories(app));
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(_folder).Select(Path.GetFileName));
        Assert.True(IOSBundle.IsApp(app));

        Assert.Throws<IOException>(() => IOSBundle.Make(_folder, "Orbit", Simulator, new PlayerSettings()));
    }

    /// <summary>
    /// <c>Info.plist</c> names the app as Player does, its version three numbers, the bundle identifier
    /// it was given, iPhone and iPad, iOS 18 the oldest, a launch screen, the Simulator's SDK it was
    /// built with, and the status bar and the orientations Player chose.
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
