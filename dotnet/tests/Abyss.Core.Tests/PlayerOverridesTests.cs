using System.Text.Json.Nodes;

namespace Abyss.Core.Tests;

/// <summary>
/// What a build profile makes of Player otherwise: each field it sets by its place in <c>player.json</c>, laid over
/// Player for its builds, the rest Player's.
/// </summary>
public sealed class PlayerOverridesTests
{
    private static readonly AssetGuid Logo = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    private static SettingsImage Image(string name) => new($"textures/{name}.png", AssetGuid.None);

    /// <summary>Player with every field otherwise than a new game's.</summary>
    private static PlayerSettings Everything()
    {
        IconLayers Layers(string platform) => new(Image($"{platform}-back"), "#102030", Image($"{platform}-front"), Image($"{platform}-mono"));
        var player = new PlayerSettings
        {
            Company = "Null Software",
            Product = "Orbit",
            Version = "1.2.3",
            Icon = new SettingsImage("textures/icon.png", Logo),
            Fullscreen = FullscreenMode.Borderless,
            Width = 800,
            Height = 600,
            Resizable = false,
            Description = "Orbit, the game",
            Copyright = "(c) Null Software",
            OverrideWindowsIcons = true,
            Identifier = "net.nullsoftware.orbit",
            MacBundleIdentifier = "net.nullsoftware.orbit.mac",
            MacIcon = Layers("mac"),
            AndroidIcon = Layers("android"),
            IOSIcon = Layers("ios"),
            AndroidPackage = "net.nullsoftware.orbit.android",
            AndroidVersionCode = 42,
            AndroidOrientation = ScreenOrientation.Portrait,
            AndroidFullscreen = false,
            AndroidMsaa = 4,
            AndroidX64 = true,
            IOSBundleIdentifier = "net.nullsoftware.orbit.ios",
            IOSOrientation = ScreenOrientation.Auto,
            IOSStatusBarHidden = false,
            IOSBuildNumber = 7,
            ThirdPartyNotices = false,
            Optimize = BuildOptimization.Size,
            CultureData = true,
            GlassShowsInterface = false,
            WebPage = WebPage.Framed,
            WebBackground = "#ffffff",
            WebAccent = "#000000",
            WebBadge = false,
        };

        foreach (int size in PlayerSettings.WindowsIconSizes)
        {
            player.WindowsIcons[size] = Image($"icon-{size}");
        }

        return player;
    }

    /// <summary>
    /// Every field of Player is one a profile can set: each taken where it differs from a new game's, and laid over a
    /// new game's Player they make the same Player again.
    /// </summary>
    [Fact]
    public void EveryFieldIsOneAProfileCanSet()
    {
        PlayerSettings everything = Everything();
        var overrides = new PlayerOverrides();

        IReadOnlyList<string> taken = overrides.Take(new PlayerSettings(), everything);

        Assert.Equal(new PlayerSettings().Fields().Keys, taken.Order(StringComparer.Ordinal));
        Assert.Equal(everything.Fields().Keys, new PlayerSettings().Fields().Keys);
        Assert.Equal(everything.ToJson(), new PlayerSettings().With(overrides).ToJson());
    }

    /// <summary>The fields a profile sets are its builds', every other Player's; Player itself is left as it is.</summary>
    [Fact]
    public void WhatAProfileSetsGoesOverPlayerAndTheRestIsPlayers()
    {
        PlayerSettings player = Everything();
        string written = player.ToJson();
        var demo = new BuildProfile("android-demo", "Android Demo", "Android");
        demo.Player.Set("product", "Orbit Demo");
        demo.Player.Set("android.package", "net.nullsoftware.orbit.demo");
        demo.Player.Set("window.width", 1024);

        PlayerSettings built = player.For(demo);

        Assert.Equal(("Orbit Demo", "net.nullsoftware.orbit.demo", 1024), (built.Product, built.AndroidPackage, built.Width));
        Assert.Equal((player.Company, player.Height, player.AndroidVersionCode, player.Icon), (built.Company, built.Height, built.AndroidVersionCode, built.Icon));
        Assert.Equal(written, player.ToJson());
        Assert.Equal(written, player.For(null).ToJson());
        Assert.Equal(written, player.For(new BuildProfile("android", "Android", "Android")).ToJson());
    }

    /// <summary>An image is set whole, its identity with its path, never one of Player's left under another's; null is none.</summary>
    [Fact]
    public void AnImageIsSetWholeAndNullIsNone()
    {
        PlayerSettings player = Everything();
        var overrides = new PlayerOverrides();
        overrides.Set("icon", JsonNode.Parse("""{ "path": "textures/demo.png" }"""));
        overrides.Set("android.icon.foreground", null);
        overrides.Set("description", null);

        PlayerSettings built = player.With(overrides);

        Assert.Equal(new SettingsImage("textures/demo.png", AssetGuid.None), built.Icon);
        Assert.Null(built.AndroidIcon.Foreground);
        Assert.Equal(player.AndroidIcon.Background, built.AndroidIcon.Background);
        Assert.Null(built.Description);
        Assert.Equal(["android.icon.foreground", "description", "icon"], overrides.Fields);
    }

    /// <summary>
    /// What a change made to a profile's Player is kept as: the fields it changed alone, those it set before kept, a
    /// section naming every field in it, and one set in place of a section the only one there.
    /// </summary>
    [Fact]
    public void AChangeKeepsTheFieldsItChangedAlone()
    {
        PlayerSettings before = Everything();
        PlayerSettings after = before.Copy();
        after.Product = "Orbit Deluxe";
        after.AndroidMsaa = 8;
        after.WindowsIcons[16] = Image("small");
        var overrides = new PlayerOverrides();
        overrides.Set("company", "Elsewhere");

        Assert.Equal(["android.msaa", "product", "windows.icons.16"], overrides.Take(before, after));
        Assert.Equal(["android.msaa", "company", "product", "windows.icons.16"], overrides.Fields);
        Assert.True(overrides.Has("windows"));
        Assert.True(overrides.Has("windows.icons"));
        Assert.False(overrides.Has("windows.icons.32"));
        Assert.False(overrides.Has("android.msa"));

        Assert.True(overrides.TryGet("android.msaa", out JsonNode? msaa));
        Assert.Equal(8, msaa!.GetValue<int>());
        Assert.False(overrides.TryGet("android", out _));

        PlayerOverrides copy = overrides.Copy();
        Assert.Equal(1, overrides.Remove("windows"));
        Assert.Equal(3, overrides.Count);
        Assert.Equal(4, copy.Count);

        copy.Set("android", null);
        Assert.Equal(["android", "company", "product", "windows.icons.16"], copy.Fields);
        copy.Set("android.msaa", 2);
        Assert.Equal(["android.msaa", "company", "product", "windows.icons.16"], copy.Fields);
        Assert.Throws<ArgumentException>(() => copy.Set("android..msaa", 2));
    }

    /// <summary>A number Player says none of is read as none whether it is left out or written as null, as a profile's overrides write it.</summary>
    [Fact]
    public void ANumberWrittenAsNullIsNone()
    {
        PlayerSettings player = PlayerSettings.Parse("""{ "abyssPlayer": 1, "android": { "versionCode": null }, "ios": { "buildNumber": null } }""");

        Assert.Null(player.AndroidVersionCode);
        Assert.Null(player.IOSBuildNumber);
    }
}
