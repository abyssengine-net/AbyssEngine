using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Which Xcode an iOS build is made with: the first with SDKs for iOS and the Simulator.</summary>
public sealed class IOSBuildSupportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ios-support-{Guid.NewGuid():N}");

    public IOSBuildSupportTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The Xcode <c>DEVELOPER_DIR</c> names, then <c>xcode-select</c>'s, then those installed: the
    /// first with both SDKs. The Command Line Tools, which have neither, are passed over, as an Xcode
    /// with one alone is.
    /// </summary>
    [Fact]
    public void TheFirstXcodeWithBothSdksIsTheOneBuiltWith()
    {
        string tools = Path.Combine(_root, "CommandLineTools");
        Directory.CreateDirectory(tools);
        string half = Xcode("Xcode-half.app", "26.0", simulator: false);
        string xcode = Xcode("Xcode.app", "26.1");
        string other = Xcode("Xcode-26.0.app", "26.0");

        IOSTools? found = IOSBuildSupport.Find(null, tools, [half, xcode, other], out IReadOnlyList<string> missing);
        Assert.Equal(new IOSTools(Developer(xcode), "26.1"), found);
        Assert.Empty(missing);

        Assert.Equal(Developer(other), IOSBuildSupport.Find(Developer(other), tools, [xcode], out _)?.Developer);
        Assert.Equal(Developer(other), IOSBuildSupport.Find(null, Developer(other), [xcode], out _)?.Developer);
    }

    /// <summary>
    /// An Xcode whose iOS SDK is 27 or later is built with as any other, its apps launching with the
    /// scene life cycle every app adopts.
    /// </summary>
    [Fact]
    public void AnXcodeWithTheIOS27SdkIsBuiltWith()
    {
        string newer = Xcode("Xcode-beta.app", "27.0");
        string older = Xcode("Xcode.app", "26.1");

        Assert.Equal("27.0", IOSBuildSupport.Find(null, Developer(newer), [newer, older], out IReadOnlyList<string> missing)?.Sdk);
        Assert.Empty(missing);
        Assert.Equal("27.0", IOSBuildSupport.Find(null, null, [newer], out _)?.Sdk);
    }

    /// <summary>
    /// A Mac icon of Apple's newer layers is compiled by the first Xcode with <c>actool</c>, of the
    /// one <c>DEVELOPER_DIR</c> names, <c>xcode-select</c>'s and those installed, no iOS platform
    /// needed; the Command Line Tools, which have none, are passed over, and with no Xcode there is none.
    /// </summary>
    [Fact]
    public void AMacIconIsCompiledByTheFirstXcodeWithActool()
    {
        string tools = Directory.CreateDirectory(Path.Combine(_root, "CommandLineTools")).FullName;
        string bare = Path.Combine(_root, "Xcode-bare.app");
        Directory.CreateDirectory(Developer(bare));
        string xcode = Path.Combine(_root, "Xcode.app");
        string actool = Path.Combine(Developer(xcode), "usr", "bin", "actool");
        Directory.CreateDirectory(Path.GetDirectoryName(actool)!);
        File.WriteAllText(actool, "actool");

        Assert.Equal(Developer(xcode), IOSBuildSupport.IconCompiler(null, tools, [bare, xcode]));
        Assert.Equal(Developer(xcode), IOSBuildSupport.IconCompiler(Developer(xcode), tools, []));
        Assert.Null(IOSBuildSupport.IconCompiler(null, tools, [bare]));
        Assert.Null(IOSBuildSupport.IconCompiler(string.Empty, null, []));
    }

    /// <summary>With no Xcode at all, the build asks for one, from the App Store, with its iOS platform.</summary>
    [Fact]
    public void WithNoXcodeTheBuildAsksForOne()
    {
        Assert.Null(IOSBuildSupport.Find(null, "/Library/Developer/CommandLineTools-not-here", [], out IReadOnlyList<string> missing));
        Assert.StartsWith("Xcode, from the App Store", Assert.Single(missing), StringComparison.Ordinal);
    }

    /// <summary>The Xcodes in a folder are the <c>Xcode*.app</c> in it, the last by name first; none in a folder that is not there.</summary>
    [Fact]
    public void TheXcodesInstalledAreThoseNamedSo()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Xcode.app"));
        Directory.CreateDirectory(Path.Combine(_root, "Xcode-beta.app"));
        Directory.CreateDirectory(Path.Combine(_root, "Simulator.app"));

        Assert.Equal(["Xcode.app", "Xcode-beta.app"], IOSBuildSupport.Installed(_root).Select(Path.GetFileName));
        Assert.Empty(IOSBuildSupport.Installed(Path.Combine(_root, "nowhere")));
    }

    /// <summary>An Xcode app in the test's folder, with the SDKs asked for at a version, each with its <c>SDKSettings.json</c>.</summary>
    private string Xcode(string name, string version, bool simulator = true)
    {
        string app = Path.Combine(_root, name);
        foreach (string platform in simulator ? ["iPhoneOS", "iPhoneSimulator"] : new[] { "iPhoneOS" })
        {
            string sdk = Path.Combine(Developer(app), "Platforms", platform + ".platform", "Developer", "SDKs", platform + ".sdk");
            Directory.CreateDirectory(sdk);
            File.WriteAllText(Path.Combine(sdk, "SDKSettings.json"), $$"""{ "Version": "{{version}}", "CanonicalName": "{{platform.ToLowerInvariant()}}{{version}}" }""");
        }

        return app;
    }

    private static string Developer(string app) => Path.Combine(app, "Contents", "Developer");

    /// <summary>Xcode's version as an app's <c>DTXcode</c> says it: its major in two digits, its minor and its patch in one each; none for what is not such a version.</summary>
    [Fact]
    public void XcodesVersionIsSaidAsItsInfoPlistSaysIt()
    {
        Assert.Equal("2611", IOSBuildSupport.XcodeNumber("26.1.1"));
        Assert.Equal("1640", IOSBuildSupport.XcodeNumber("16.4"));
        Assert.Equal("2600", IOSBuildSupport.XcodeNumber("26"));
        Assert.Equal("0941", IOSBuildSupport.XcodeNumber("9.4.1"));
        Assert.Null(IOSBuildSupport.XcodeNumber("26.10"));
        Assert.Null(IOSBuildSupport.XcodeNumber("26.1.1.1"));
        Assert.Null(IOSBuildSupport.XcodeNumber("twenty-six"));
    }

    /// <summary>
    /// What an app says of what built it is read from Xcode's version.plist, the SDK's
    /// SystemVersion.plist, the Simulator's or a device's, and macOS's; none where one is missing.
    /// </summary>
    [Fact]
    public void WhatBuiltAnAppIsReadFromXcodeAndTheMac()
    {
        string app = Xcode("Xcode.app", "26.1");
        Plist(Path.Combine(app, "Contents", "version.plist"), ("CFBundleShortVersionString", "26.1.1"), ("ProductBuildVersion", "17B100"));
        foreach ((string platform, string build) in ((string Platform, string Build)[])[("iPhoneOS", "23B77"), ("iPhoneSimulator", "23B78")])
        {
            Plist(Path.Combine(Developer(app), "Platforms", platform + ".platform", "Developer", "SDKs", platform + ".sdk", "System", "Library", "CoreServices", "SystemVersion.plist"), ("ProductBuildVersion", build), ("ProductVersion", "26.1"));
        }

        string machine = Path.Combine(_root, "SystemVersion.plist");
        Plist(machine, ("ProductBuildVersion", "25F84"));
        var tools = new IOSTools(Developer(app), "26.1");

        Assert.Equal(new XcodeToolchain("2611", "17B100", "23B77", "25F84"), IOSBuildSupport.Toolchain(tools, simulator: false, machine));
        Assert.Equal("23B78", IOSBuildSupport.Toolchain(tools, simulator: true, machine)?.SdkBuild);
        Assert.Null(IOSBuildSupport.Toolchain(tools, simulator: false, Path.Combine(_root, "none.plist")));
        File.Delete(Path.Combine(app, "Contents", "version.plist"));
        Assert.Null(IOSBuildSupport.Toolchain(tools, simulator: false, machine));
    }

    /// <summary>A plist of string values, as Apple's version files are.</summary>
    private static void Plist(string path, params (string Key, string Value)[] values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">\n<dict>\n"
            + string.Concat(values.Select(value => $"\t<key>{value.Key}</key>\n\t<string>{value.Value}</string>\n")) + "</dict>\n</plist>\n");
    }
}
