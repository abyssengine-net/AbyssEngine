using System.Buffers.Binary;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game built on a Mac made an app: what the build put in a plain folder moved into it as Apple lays
/// one out, its <c>Info.plist</c> saying what it is, and its icon an <c>.icns</c> file.
/// </summary>
public sealed class MacBundleTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-mac-bundle-{Guid.NewGuid():N}");

    public MacBundleTests() => Directory.CreateDirectory(_folder);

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
    /// The executable and the packages' libraries go in <c>Contents/MacOS</c>; the packs, the notices and
    /// the icon in <c>Contents/Resources</c>; beside them <c>Info.plist</c> and <c>PkgInfo</c>; nothing is
    /// left beside the app, and an app made before is made again in its place. With no executable there
    /// is no app to make.
    /// </summary>
    [Fact]
    public void WhatWasBuiltIsMovedIntoTheAppAsAppleLaysOneOut()
    {
        void Built()
        {
            File.WriteAllText(Path.Combine(_folder, "Orbit"), "a game");
            File.WriteAllText(Path.Combine(_folder, "libjolt.dylib"), "a library");
            File.WriteAllText(Path.Combine(_folder, Pack.Main), "a pack");
            File.WriteAllText(Path.Combine(_folder, "levels.abypack"), "a pack of a group");
            File.WriteAllText(Path.Combine(_folder, ThirdPartyNotices.FileName), "licenses");
        }

        Built();
        File.WriteAllText(Path.Combine(_folder, "Orbit.app"), "in the way");
        File.Delete(Path.Combine(_folder, "Orbit.app"));
        Directory.CreateDirectory(Path.Combine(_folder, "Orbit.app", "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(_folder, "Orbit.app", "Contents", "MacOS", "stale"), "from before");

        var icons = new Dictionary<int, byte[]> { [16] = [1, 2, 3], [32] = [4, 5] };
        string app = MacBundle.Make(_folder, "Orbit", new PlayerSettings { Product = "Orbit", MacBundleIdentifier = Identifier }, icons);

        Assert.Equal(Path.Combine(_folder, "Orbit.app"), app);
        string code = Path.Combine(app, "Contents", "MacOS");
        string resources = Path.Combine(app, "Contents", "Resources");
        Assert.Equal(["Orbit", "libjolt.dylib"], Directory.EnumerateFiles(code).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["Orbit.icns", ThirdPartyNotices.FileName, Pack.Main, "levels.abypack"],
            Directory.EnumerateFiles(resources).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Info.plist")));
        Assert.Equal("APPL????", File.ReadAllText(Path.Combine(app, "Contents", "PkgInfo")));
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(_folder).Select(Path.GetFileName));

        // With no icon, macOS's own: no .icns, and none named.
        Built();
        app = MacBundle.Make(_folder, "Orbit", new PlayerSettings { MacBundleIdentifier = Identifier }, new Dictionary<int, byte[]>());
        Assert.False(File.Exists(Path.Combine(app, "Contents", "Resources", "Orbit.icns")));
        Assert.DoesNotContain("CFBundleIconFile", File.ReadAllText(Path.Combine(app, "Contents", "Info.plist")), StringComparison.Ordinal);

        Assert.Throws<IOException>(() => MacBundle.Make(_folder, "Gone", new PlayerSettings { MacBundleIdentifier = Identifier }, new Dictionary<int, byte[]>()));
    }

    private const string Identifier = "net.abyssengine.orbit";

    /// <summary>
    /// An app is not made with no bundle identifier: none is made up of the company and the product,
    /// as one would name a domain nobody may own.
    /// </summary>
    [Fact]
    public void NoBundleIdentifierIsMadeUp()
    {
        var player = new PlayerSettings { Company = "Abyss Samples", Product = "Orbit" };
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => MacBundle.InfoPlist(player, "Orbit", null));
        Assert.Equal(GameBuilder.NoBundleIdentifier, refused.Message);
    }

    /// <summary>
    /// Its <c>Info.plist</c> says its name and its version from Player, the version as three numbers,
    /// its bundle identifier, its executable and its icon, that it is a game, the oldest macOS it runs
    /// on, and its copyright - each written so XML holds it.
    /// </summary>
    [Fact]
    public void ItsInfoPlistSaysWhatItIs()
    {
        var player = new PlayerSettings { Company = "Abyss & Co", Product = "Orbit <3", Version = "2.0.1-preview", Copyright = "Mine", MacBundleIdentifier = "net.abyss-co.orbit-3" };
        string plist = MacBundle.InfoPlist(player, "Orbit 3", "Orbit 3.icns");

        string Said(string key)
        {
            int at = plist.IndexOf($"<key>{key}</key>", StringComparison.Ordinal);
            Assert.True(at >= 0, key);
            int start = plist.IndexOf("<string>", at, StringComparison.Ordinal) + "<string>".Length;
            return plist[start..plist.IndexOf("</string>", start, StringComparison.Ordinal)];
        }

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", plist, StringComparison.Ordinal);
        Assert.Equal("Orbit &lt;3", Said("CFBundleName"));
        Assert.Equal("Orbit &lt;3", Said("CFBundleDisplayName"));
        Assert.Equal("Orbit 3", Said("CFBundleExecutable"));
        Assert.Equal("Orbit 3.icns", Said("CFBundleIconFile"));
        Assert.Equal("net.abyss-co.orbit-3", Said("CFBundleIdentifier"));
        Assert.Equal(("2.0.1", "2.0.1"), (Said("CFBundleShortVersionString"), Said("CFBundleVersion")));
        Assert.Equal("APPL", Said("CFBundlePackageType"));
        Assert.Equal("public.app-category.games", Said("LSApplicationCategoryType"));
        Assert.Equal(MacBundle.MinimumSystem, Said("LSMinimumSystemVersion"));
        Assert.Equal("Mine", Said("NSHumanReadableCopyright"));
        Assert.Contains("<key>NSHighResolutionCapable</key>\n\t<true/>", plist, StringComparison.Ordinal);
        Assert.EndsWith("</dict>\n</plist>\n", plist, StringComparison.Ordinal);
    }

    /// <summary>
    /// An <c>.icns</c> file is its type and its whole length, then an entry for each size at every type
    /// it stands for - its own, and twice another's for a Retina screen - each its type, its length with
    /// its eight bytes of header, and the PNG; a size not given is left out.
    /// </summary>
    [Fact]
    public void AnIcnsFileHoldsEachSizeAtEveryEntryItIs()
    {
        byte[] icns = MacBundle.Icns(new Dictionary<int, byte[]> { [16] = [1], [32] = [2, 2], [1024] = [3, 3, 3] });

        Assert.Equal("icns", Encoding.ASCII.GetString(icns, 0, 4));
        Assert.Equal(icns.Length, BinaryPrimitives.ReadInt32BigEndian(icns.AsSpan(4)));

        var entries = new List<(string Type, byte[] Data)>();
        for (int at = 8; at < icns.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(icns.AsSpan(at + 4));
            entries.Add((Encoding.ASCII.GetString(icns, at, 4), icns[(at + 8)..(at + length)]));
            at += length;
        }

        Assert.Equal(["icp4", "icp5", "ic10", "ic11"], entries.Select(entry => entry.Type));
        Assert.Equal([[1], [2, 2], [3, 3, 3], [2, 2]], entries.Select(entry => entry.Data));
    }
}
