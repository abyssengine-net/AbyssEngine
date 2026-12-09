using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Edit > Project Settings: Player, read from <c>settings/player.json</c> - or the build's settings
/// before it has one - and written back as each change is finished; what follows other fields until
/// typed; the icon, and each Windows size's own; what Windows will show; and the search.
/// </summary>
public sealed class ProjectSettingsViewModelTests : IDisposable
{
    private static readonly AssetGuid LogoId = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-project-settings-vm-{Guid.NewGuid():N}", "Orbiting");
    private readonly List<World> _worlds = [];

    public ProjectSettingsViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "art"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Logo(256), Path.Combine(Assets, "art", "logo.png"));
        File.WriteAllText(Path.Combine(Assets, "art", "logo.png" + AssetDatabase.Sidecar), $$"""{ "version": 1, "guid": "{{LogoId}}" }""");
        File.Copy(Logo(16), Path.Combine(Assets, "art", "small.png"));
        File.WriteAllText(Path.Combine(Assets, "art", "notes.txt"), "not an image");
        File.WriteAllBytes(Path.Combine(Assets, "art", "flat.bmp"), Bmp(24));

        new BuildSettings { Scenes = { new BuildScene("scenes/orbit.scene", AssetGuid.None) } }.Write(_game);
        new PlayerSettings { Product = "Orbit", Width = 1920, Height = 1080 }.Write(_game);
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A BMP <paramref name="side"/> pixels square of one color, (200, 40, 120): 24 bits a pixel, rows bottom up.</summary>
    private static byte[] Bmp(int side)
    {
        int row = ((side * 3) + 3) & ~3;
        byte[] bytes = new byte[54 + (row * side)];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), side);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), side);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int at = 54 + (y * row) + (x * 3);
                (bytes[at], bytes[at + 1], bytes[at + 2]) = (120, 40, 200);
            }
        }

        return bytes;
    }

    private static string Logo(int size, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "icons", "logo", $"abyss_{size}.png"));

    private EditorViewModel Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.ProjectSettings.Reload();
        return editor;
    }

    private PlayerSettings Written => PlayerSettings.Parse(File.ReadAllText(PlayerSettings.FileIn(_game)));

    /// <summary>
    /// Opened, it shows what <c>player.json</c> says; a change is written once saved, and
    /// <c>build.json</c> is left as it was. A game with no <c>player.json</c> starts as every game does.
    /// </summary>
    [Fact]
    public void PlayerShowsItsFileAndWritesItOnSave()
    {
        string build = File.ReadAllText(BuildSettings.FileIn(_game));
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        Assert.True(settings.HasGame);
        Assert.Null(settings.Problem);
        Assert.Equal(("Orbit", 1920, 1080), (settings.Product, settings.Width, settings.Height));

        settings.Company = "Abyss Samples";
        Assert.Equal(string.Empty, Written.Company);
        settings.Save();

        Assert.Equal(("Abyss Samples", "Orbit", 1920), (Written.Company, Written.Product, Written.Width));
        Assert.Equal(build, File.ReadAllText(BuildSettings.FileIn(_game)));

        File.Delete(PlayerSettings.FileIn(_game));
        ProjectSettingsViewModel fresh = Editor().ProjectSettings;
        Assert.Equal((string.Empty, PlayerSettings.DefaultWidth, PlayerSettings.DefaultHeight), (fresh.Product, fresh.Width, fresh.Height));
    }

    /// <summary>
    /// The description follows the product's name and the copyright the year and the company, shown
    /// as they will be built, until somebody types their own; emptied, they follow again.
    /// </summary>
    [Fact]
    public void TheDescriptionAndTheCopyrightFollowUntilTyped()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Year = 2026;

        Assert.Equal(("Orbit", true), (settings.Description, settings.DescriptionFollows));
        Assert.Equal((string.Empty, true), (settings.Copyright, settings.CopyrightFollows));

        settings.Company = "Abyss Samples";
        settings.Product = "Orbit: moons";
        Assert.Equal("Orbit: moons", settings.Description);
        Assert.Equal("© 2026 Abyss Samples", settings.Copyright);

        settings.SetDescription("A game of moons");
        settings.SetCopyright("Nobody's");
        Assert.Equal(("A game of moons", false, "Nobody's", false), (settings.Description, settings.DescriptionFollows, settings.Copyright, settings.CopyrightFollows));
        settings.Save();
        Assert.Equal(("A game of moons", "Nobody's"), (Written.Description, Written.Copyright));

        settings.SetDescription(string.Empty);
        settings.SetCopyright(string.Empty);
        settings.Save();
        Assert.True(settings.DescriptionFollows && settings.CopyrightFollows);
        Assert.Null(Written.Description);
        Assert.Null(Written.Copyright);
    }

    /// <summary>
    /// What Windows will show follows every field as it is typed: the executable named after the
    /// product as a file can be named, its version as four numbers; with no product, after the
    /// game's folder, which the empty field shows grayed.
    /// </summary>
    [Fact]
    public void WhatWindowsWillShowFollowsEveryField()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Year = 2026;
        settings.Company = "Abyss Samples";
        settings.Product = "Orbit: moons";
        settings.Version = "1.4.2";

        WindowsDetails details = settings.Details;
        Assert.Equal(
            ("Abyss Samples", "Orbit: moons", "Orbit: moons", "© 2026 Abyss Samples", "1.4.2", "Orbit moons.exe"),
            (details.Company, details.Product, details.Description, details.Copyright, details.Version, details.FileName));
        Assert.Equal("1.4.2.0", settings.FileVersion);

        settings.Product = string.Empty;
        Assert.Equal(("Orbiting", "Orbiting.exe", "Orbiting"), (settings.ExecutableName, settings.Details.FileName, settings.ProductHint));
        Assert.Equal("Orbiting", settings.Details.Product);
    }

    /// <summary>
    /// The Mac app's bundle identifier is empty until one is typed, whatever the company and the
    /// product say, and the one typed is saved; emptied, it is none again.
    /// </summary>
    [Fact]
    public void TheBundleIdentifierIsEmptyUntilTyped()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Company = "Abyss Samples";
        settings.Product = "Orbit: moons";
        Assert.Equal(string.Empty, settings.BundleIdentifier);

        settings.SetBundleIdentifier("net.abyss.orbit");
        settings.Save();
        Assert.Equal("net.abyss.orbit", settings.BundleIdentifier);
        Assert.Equal("net.abyss.orbit", PlayerSettings.Read(_game).MacBundleIdentifier);

        settings.SetBundleIdentifier(string.Empty);
        settings.Save();
        Assert.Equal(string.Empty, settings.BundleIdentifier);
        Assert.Null(PlayerSettings.Read(_game).MacBundleIdentifier);
    }

    /// <summary>
    /// macOS's and Android's names follow the Identifier until each is typed, and follow it again
    /// emptied; the Identifier says which platform following it refuses it, and a name typed that its
    /// platform refuses is said under it.
    /// </summary>
    [Fact]
    public void EachPlatformsNameFollowsTheIdentifierUntilTyped()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.SetIdentifier("net.abyss.orbit");
        settings.Save();
        Assert.Equal("net.abyss.orbit", PlayerSettings.Read(_game).Identifier);
        Assert.Equal(("net.abyss.orbit", true), (settings.BundleIdentifier, settings.BundleIdentifierFollows));
        Assert.Equal(("net.abyss.orbit", true), (settings.AndroidPackage, settings.AndroidPackageFollows));
        Assert.Null(settings.IdentifierProblem);

        // A hyphen Android refuses, said at the Identifier while Android follows it, and not once it has its own.
        settings.SetIdentifier("net.abyss-samples.orbit");
        Assert.StartsWith("Android takes ", settings.IdentifierProblem, StringComparison.Ordinal);
        Assert.Contains("give Android a Package Name of its own", settings.IdentifierProblem, StringComparison.Ordinal);
        settings.SetAndroidPackage("net.abyss_samples.orbit");
        Assert.Null(settings.IdentifierProblem);
        Assert.Equal(("net.abyss_samples.orbit", false), (settings.AndroidPackage, settings.AndroidPackageFollows));
        Assert.Null(settings.AndroidPackageProblem);

        // An underscore Apple refuses, said at the Identifier while macOS and iOS follow it, and typed,
        // under each one's own.
        settings.SetIdentifier("net.abyss_samples.orbit");
        Assert.StartsWith("macOS takes ", settings.IdentifierProblem, StringComparison.Ordinal);
        settings.SetBundleIdentifier("net.abyss_samples.orbit");
        Assert.StartsWith("iOS takes ", settings.IdentifierProblem, StringComparison.Ordinal);
        Assert.Contains("give iOS a Bundle Identifier of its own", settings.IdentifierProblem, StringComparison.Ordinal);
        Assert.Equal("macOS takes letters, digits and hyphens between dots", settings.BundleIdentifierProblem);
        Assert.Equal(("net.abyss_samples.orbit", true), (settings.IOSBundleIdentifier, settings.IOSBundleIdentifierFollows));
        settings.SetIOSBundleIdentifier("net.abyss_samples.orbit");
        Assert.Null(settings.IdentifierProblem);
        Assert.Equal("iOS takes letters, digits and hyphens between dots", settings.IOSBundleIdentifierProblem);
        settings.SetIOSBundleIdentifier("net.abyss-samples.orbit-ios");
        Assert.Null(settings.IOSBundleIdentifierProblem);
        settings.Save();
        Assert.Equal("net.abyss-samples.orbit-ios", PlayerSettings.Read(_game).IOSBundleIdentifier);

        settings.SetBundleIdentifier(string.Empty);
        settings.SetAndroidPackage(string.Empty);
        settings.SetIOSBundleIdentifier(string.Empty);
        settings.Save();
        Assert.Equal(("net.abyss_samples.orbit", true), (settings.BundleIdentifier, settings.BundleIdentifierFollows));
        Assert.True(settings.AndroidPackageFollows);
        Assert.True(settings.IOSBundleIdentifierFollows);
        Assert.Null(PlayerSettings.Read(_game).MacBundleIdentifier);
        Assert.Null(PlayerSettings.Read(_game).AndroidPackage);
        Assert.Null(PlayerSettings.Read(_game).IOSBundleIdentifier);
    }

    /// <summary>
    /// iOS's build number is 1 until a number is typed, 1 again emptied, what is not digits not taken, and
    /// one App Store Connect does not take said under it. Saved with Player.
    /// </summary>
    [Fact]
    public void IOSsBuildNumberIsTypedAndSaid()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        Assert.Equal(("1", true, null), (settings.IOSBuildNumber, settings.IOSBuildNumberFollows, settings.IOSBuildNumberProblem));
        settings.SetIOSBuildNumber("12");
        Assert.Equal(("12", false), (settings.IOSBuildNumber, settings.IOSBuildNumberFollows));
        settings.SetIOSBuildNumber("twelve");
        Assert.Equal("12", settings.IOSBuildNumber);
        settings.SetIOSBuildNumber("0");
        Assert.Equal("App Store Connect takes a whole number from 1", settings.IOSBuildNumberProblem);
        settings.SetIOSBuildNumber("13");
        settings.Save();
        Assert.Equal(13, PlayerSettings.Read(_game).IOSBuildNumber);

        settings.SetIOSBuildNumber(string.Empty);
        settings.Save();
        Assert.Equal(("1", true), (settings.IOSBuildNumber, settings.IOSBuildNumberFollows));
        Assert.Null(PlayerSettings.Read(_game).IOSBuildNumber);

        // An upload raises it past the number taken, Player read again first; never lowers it.
        PlayerSettings onDisk = PlayerSettings.Read(_game);
        onDisk.Company = "Null Software";
        onDisk.Write(_game);
        settings.RaiseIOSBuildNumber(1);
        Assert.Equal(("2", "Null Software"), (settings.IOSBuildNumber, settings.Company));
        Assert.Equal(2, PlayerSettings.Read(_game).IOSBuildNumber);
        settings.SetIOSBuildNumber("40");
        settings.Save();
        settings.RaiseIOSBuildNumber(5);
        Assert.Equal(40, PlayerSettings.Read(_game).IOSBuildNumber);
    }

    /// <summary>
    /// Android's version code follows the Version until a number is typed, and follows it again
    /// emptied; what is not digits is not taken; a number Google Play does not take is said under it,
    /// and so is a Version none can be worked out of while it follows.
    /// </summary>
    [Fact]
    public void TheVersionCodeFollowsTheVersionUntilTyped()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Version = "1.2.3";
        Assert.Equal(("10203", true), (settings.AndroidVersionCode, settings.AndroidVersionCodeFollows));
        Assert.Null(settings.AndroidVersionCodeProblem);

        settings.SetAndroidVersionCode("57");
        settings.SetAndroidVersionCode("57x");
        Assert.Equal(("57", false), (settings.AndroidVersionCode, settings.AndroidVersionCodeFollows));
        settings.Save();
        Assert.Equal(57, PlayerSettings.Read(_game).AndroidVersionCode);

        settings.SetAndroidVersionCode("0");
        Assert.StartsWith("Google Play takes a whole number from 1", settings.AndroidVersionCodeProblem, StringComparison.Ordinal);
        settings.SetAndroidVersionCode("99999999999");
        Assert.NotNull(settings.AndroidVersionCodeProblem);

        settings.SetAndroidVersionCode(string.Empty);
        settings.Version = "1.100.0";
        Assert.True(settings.AndroidVersionCodeFollows);
        Assert.StartsWith("none can be worked out of a Version", settings.AndroidVersionCodeProblem, StringComparison.Ordinal);
        settings.Save();
        Assert.Null(PlayerSettings.Read(_game).AndroidVersionCode);
    }

    /// <summary>
    /// Where the website keeps the app's number for the online project, Version Code and Build Number show the next
    /// store build's - past the website's last, or Player's where that is above - marked as the website's; a number
    /// typed is set there as Player is saved, the website's last one below it, lower or higher; what the website
    /// refuses, a member's change, is said under the field.
    /// </summary>
    [Fact]
    public void TheStoreNumbersAreTheWebsitesWhereItKeepsThem()
    {
        var website = new StoreNumbersWebsite();
        AccountViewModel account = website.SignedIn();
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.StoreNumbers = new StoreNumbersViewModel(() => account, () => StoreNumbersWebsite.Rocket) { AskEvery = TimeSpan.Zero };
        settings.Version = "1.2.3";
        settings.SetAndroidPackage("net.acme.rocket");
        settings.SetIOSBundleIdentifier("net.acme.rocket");
        Assert.Equal(("10203", true, false), (settings.AndroidVersionCode, settings.AndroidVersionCodeFollows, settings.AndroidVersionCodeOnline));

        website.Keep(BuildStore.GooglePlay, "net.acme.rocket", 20000);
        website.Keep(BuildStore.AppStore, "net.acme.rocket", 41);
        Until(settings, () => settings.AndroidVersionCodeOnline && settings.IOSBuildNumberOnline);
        Assert.Equal(("20001", false), (settings.AndroidVersionCode, settings.AndroidVersionCodeFollows));
        Assert.Equal(("42", false), (settings.IOSBuildNumber, settings.IOSBuildNumberFollows));

        settings.SetAndroidVersionCode("30000");
        settings.Save();
        Assert.Equal("30000", settings.AndroidVersionCode);
        Until(settings, () => website.LastOf(BuildStore.GooglePlay, "net.acme.rocket") == 29999);

        settings.SetAndroidVersionCode("500");
        settings.Save();
        Until(settings, () => website.LastOf(BuildStore.GooglePlay, "net.acme.rocket") == 499);
        Assert.Equal("500", settings.AndroidVersionCode);
        Assert.Equal(500, PlayerSettings.Read(_game).AndroidVersionCode);

        website.Refusal = "Only the owners and admins of 'acme' number the builds of its projects.";
        settings.SetIOSBuildNumber("60");
        settings.Save();
        Until(settings, () => settings.StoreNumbersProblem is not null);
        Assert.Equal(website.Refusal, settings.StoreNumbersProblem);
        Assert.Equal(41, website.LastOf(BuildStore.AppStore, "net.acme.rocket"));

        // Asked again, the website's 41 stands, and Player's 60, above the 42 after it, is the next.
        Until(settings, () => settings.StoreNumbers!.LastOf(BuildStore.AppStore, "net.acme.rocket") == 41);
        Assert.Equal("60", settings.IOSBuildNumber);
    }

    /// <summary>Watches and pumps the website's store numbers until <paramref name="done"/>.</summary>
    private static void Until(ProjectSettingsViewModel settings, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            settings.WatchStoreNumbers();
            settings.StoreNumbers?.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(5);
        }
    }

    /// <summary>A window's size is kept to what a screen can be, from one pixel to 16384; and each setting is saved as it is.</summary>
    [Fact]
    public void TheWindowIsKeptToWhatAScreenCanBe()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;

        settings.Width = 0;
        settings.Height = 100_000;
        Assert.Equal((1, 16384), (settings.Width, settings.Height));

        settings.Fullscreen = FullscreenMode.Borderless;
        settings.Resizable = false;
        settings.Width = 800;
        settings.Height = 600;
        settings.Save();
        Assert.Equal((FullscreenMode.Borderless, false, 800, 600), (Written.Fullscreen, Written.Resizable, Written.Width, Written.Height));

        Assert.True(settings.ThirdPartyNotices);
        settings.ThirdPartyNotices = false;
        settings.Save();
        Assert.False(Written.ThirdPartyNotices);
    }

    /// <summary>
    /// The icon is an image under the assets - a PNG, a JPEG, a BMP or a TGA - dropped by its path
    /// under them or its whole path, saved with its identity; what is no image, or is outside the
    /// assets, is not taken; none empties it.
    /// </summary>
    [Fact]
    public void TheIconIsAnImageFromTheAssets()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;

        Assert.True(settings.SetIcon("art/logo.png"));
        Assert.Equal(new SettingsImage("art/logo.png", LogoId), settings.Icon);
        Assert.Equal(new SettingsImage("art/logo.png", LogoId), Written.Icon);

        Assert.True(settings.SetIcon(Path.Combine(Assets, "art", "small.png")));
        Assert.Equal("art/small.png", Written.Icon?.Path);
        Assert.True(Written.Icon?.Guid.Known);

        Assert.False(settings.SetIcon("art/notes.txt"));
        Assert.False(settings.SetIcon(Path.Combine(_game, "outside.png")));
        Assert.Equal("art/small.png", settings.Icon?.Path);

        Assert.True(settings.SetIcon("art/flat.bmp"));
        Assert.Equal("art/flat.bmp", Written.Icon?.Path);
        IconPicture flat = Assert.IsType<IconPicture>(settings.Picture(settings.Icon, 16));
        Assert.Null(flat.Problem);
        Assert.Equal([200, 40, 120, 255], flat.Pixels![..4]);

        Assert.True(settings.SetIcon(null));
        Assert.Null(Written.Icon);
    }

    /// <summary>
    /// A Windows size is given an image of its own, which it is made from while Override for Windows
    /// is ticked and the default icon is not; only a size the executable carries; none gives it back
    /// to the default icon.
    /// </summary>
    [Fact]
    public void AWindowsSizeIsGivenAnImageOfItsOwn()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.SetIcon("art/logo.png");

        Assert.True(settings.SetWindowsIcon(16, "art/small.png"));
        Assert.False(settings.SetWindowsIcon(17, "art/small.png"));
        Assert.False(settings.SetWindowsIcon(32, "art/notes.txt"));
        Assert.Equal("art/small.png", settings.WindowsIconOf(16)?.Path);
        Assert.Null(settings.WindowsIconOf(32));
        Assert.Equal("art/logo.png", settings.IconFor(16)?.Path);

        settings.OverrideWindowsIcons = true;
        settings.Save();
        Assert.Equal("art/small.png", settings.IconFor(16)?.Path);
        Assert.Equal("art/logo.png", settings.IconFor(32)?.Path);
        Assert.True(Written.OverrideWindowsIcons);
        Assert.Equal("art/small.png", Assert.Single(Written.WindowsIcons).Value.Path);

        Assert.True(settings.SetWindowsIcon(16, string.Empty));
        Assert.Empty(Written.WindowsIcons);
        Assert.Equal("art/logo.png", settings.IconFor(16)?.Path);
    }

    /// <summary>
    /// An icon is shown as the build would make it, at the size asked: its pixels, four bytes each,
    /// kept until its file changes; one that is no image says why; none shows nothing.
    /// </summary>
    [Fact]
    public void AnIconIsShownAsTheBuildWouldMakeIt()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.SetIcon("art/logo.png");

        IconPicture picture = Assert.IsType<IconPicture>(settings.Picture(settings.Icon, 48));
        Assert.Equal((48, 48 * 48 * 4), (picture.Size, picture.Pixels?.Length));
        Assert.Null(picture.Problem);
        Assert.Same(picture, settings.Picture(settings.Icon, 48));
        Assert.NotEqual(picture.Version, settings.Picture(settings.Icon, 16)?.Version);

        File.Copy(Logo(16), Path.Combine(Assets, "art", "logo.png"), overwrite: true);
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "art", "logo.png"), DateTime.UtcNow.AddMinutes(1));
        IconPicture again = Assert.IsType<IconPicture>(settings.Picture(settings.Icon, 48));
        Assert.NotEqual(picture.Version, again.Version);

        File.WriteAllText(Path.Combine(Assets, "art", "broken.png"), "not an image");
        IconPicture broken = Assert.IsType<IconPicture>(settings.Picture(new SettingsImage("art/broken.png", AssetGuid.None), 32));
        Assert.Null(broken.Pixels);
        Assert.Contains("broken.png", broken.Problem, StringComparison.Ordinal);

        Assert.Null(settings.Picture(null, 32));
    }

    /// <summary>
    /// macOS's, Android's and iOS's icon layers are images from the assets, a background's color taking
    /// the place of its image; each platform's picture follows the Default Icon until a layer is set,
    /// and is kept while they are shown at once, frame after frame, made again only as its own layers
    /// or their files change.
    /// </summary>
    [Fact]
    public void EachPlatformsIconIsKeptWhileBothAreShown()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        Assert.Null(settings.LayeredPicture(LayeredPlatform.Mac, 48));
        settings.SetIcon("art/logo.png");

        IconPicture mac = Assert.IsType<IconPicture>(settings.LayeredPicture(LayeredPlatform.Mac, 48));
        IconPicture android = Assert.IsType<IconPicture>(settings.LayeredPicture(LayeredPlatform.Android, 48));
        IconPicture ios = Assert.IsType<IconPicture>(settings.LayeredPicture(LayeredPlatform.IOS, 48));
        Assert.Equal((48 * 48 * 4, 48 * 48 * 4, 48 * 48 * 4), (mac.Pixels?.Length, android.Pixels?.Length, ios.Pixels?.Length));
        Assert.Equal(0, ios.Pixels![3]);
        Assert.Equal(255, ios.Pixels[((24 * 48) + 24) * 4 + 3]);
        for (int frame = 0; frame < 3; frame++)
        {
            Assert.Same(mac, settings.LayeredPicture(LayeredPlatform.Mac, 48));
            Assert.Same(android, settings.LayeredPicture(LayeredPlatform.Android, 48));
            Assert.Same(ios, settings.LayeredPicture(LayeredPlatform.IOS, 48));
        }

        Assert.True(settings.SetIconLayer(LayeredPlatform.Android, IconLayer.Foreground, "art/small.png"));
        Assert.False(settings.SetIconLayer(LayeredPlatform.Android, IconLayer.Monochrome, "art/notes.txt"));
        settings.SetIconBackgroundColor(LayeredPlatform.Android, "#1D2A44");
        Assert.True(settings.BackgroundIsColor(LayeredPlatform.Android));
        Assert.Equal(new IconLayers(null, "#1d2a44", new SettingsImage("art/small.png", Written.AndroidIcon.Foreground!.Guid)), Written.AndroidIcon);
        Assert.Same(mac, settings.LayeredPicture(LayeredPlatform.Mac, 48));
        IconPicture layered = Assert.IsType<IconPicture>(settings.LayeredPicture(LayeredPlatform.Android, 48));
        Assert.NotEqual(android.Version, layered.Version);
        Assert.Same(layered, settings.LayeredPicture(LayeredPlatform.Android, 48));

        File.SetLastWriteTimeUtc(Path.Combine(Assets, "art", "small.png"), DateTime.UtcNow.AddMinutes(1));
        Assert.NotSame(layered, settings.LayeredPicture(LayeredPlatform.Android, 48));
        Assert.Same(mac, settings.LayeredPicture(LayeredPlatform.Mac, 48));

        Assert.True(settings.SetIconLayer(LayeredPlatform.Android, IconLayer.Background, "art/logo.png"));
        Assert.False(settings.BackgroundIsColor(LayeredPlatform.Android));
        Assert.Null(Written.AndroidIcon.BackgroundColor);

        Assert.Same(ios, settings.LayeredPicture(LayeredPlatform.IOS, 48));
        settings.SetIconBackgroundColor(LayeredPlatform.IOS, "#0A0B0C");
        Assert.True(settings.SetIconLayer(LayeredPlatform.IOS, IconLayer.Foreground, "art/small.png"));
        Assert.Equal(new IconLayers(null, "#0a0b0c", new SettingsImage("art/small.png", Written.IOSIcon.Foreground!.Guid)), Written.IOSIcon);
        Assert.NotSame(ios, settings.LayeredPicture(LayeredPlatform.IOS, 48));
        Assert.Equal(IconLayers.None, Written.MacIcon);
    }

    /// <summary>
    /// Player's platform tabs are Build Settings' platforms in its order, and open on the one picked
    /// there until one is chosen; a search lights each tab with a field it finds, and moves off a
    /// tab it finds nothing in to the first it does, but not off one it finds something in; and
    /// every field of every tab is one the search finds Player by.
    /// </summary>
    [Fact]
    public void PlayersPlatformTabsFollowBuildSettingsAndTheSearch()
    {
        EditorViewModel editor = Editor();
        ProjectSettingsViewModel settings = editor.ProjectSettings;
        Assert.Equal(["Windows", "Linux", "macOS", "Web", "Android", "iOS"], ProjectSettingsViewModel.PlayerPlatforms.Select(platform => platform.Name));

        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Web.Name));
        Assert.Equal(GamePlatform.Web, settings.PlayerPlatform);
        settings.PlayerPlatform = GamePlatform.Linux;
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Android.Name));
        Assert.Equal(GamePlatform.Linux, settings.PlayerPlatform);

        settings.Search = "system bars";
        Assert.Equal(GamePlatform.Android, settings.PlayerPlatform);
        Assert.Equal([GamePlatform.Android], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));

        settings.Search = "window";
        Assert.Equal(GamePlatform.Windows, settings.PlayerPlatform);
        Assert.Equal([GamePlatform.Windows, GamePlatform.Linux, GamePlatform.Mac], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));
        settings.PlayerPlatform = GamePlatform.Mac;
        settings.Search = "resizable";
        Assert.Equal(GamePlatform.Mac, settings.PlayerPlatform);

        settings.Search = "icon";
        Assert.Equal([GamePlatform.Mac, GamePlatform.Android, GamePlatform.IOS], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));
        settings.Search = "orientation";
        Assert.Equal([GamePlatform.Android, GamePlatform.IOS], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));
        settings.Search = "status bar";
        Assert.Equal([GamePlatform.IOS], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));
        settings.Search = "bundle identifier";
        Assert.Equal([GamePlatform.Mac, GamePlatform.IOS], ProjectSettingsViewModel.PlayerPlatforms.Where(settings.Found));
        Assert.Equal(GamePlatform.IOS, settings.PlayerPlatform);
        settings.PlayerPlatform = GamePlatform.Mac;
        settings.Search = "company";
        Assert.DoesNotContain(ProjectSettingsViewModel.PlayerPlatforms, settings.Found);
        Assert.Equal(GamePlatform.Mac, settings.PlayerPlatform);

        foreach (string field in (string[])["Optimize For", "Culture Data", "Accent Color", "Version Code", "Resizable Window", "macOS"])
        {
            settings.Search = field;
            Assert.Contains(ProjectSettingsViewModel.PlayerCategory, settings.Categories);
        }

        settings.Search = string.Empty;
        Assert.DoesNotContain(ProjectSettingsViewModel.PlayerPlatforms, settings.Found);
    }

    /// <summary>
    /// Player that cannot be read is said, and left as it is on the disk: nothing is written over it.
    /// </summary>
    [Fact]
    public void PlayerThatCannotBeReadIsLeftAsItIs()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PlayerSettings.FileIn(_game))!);
        File.WriteAllText(PlayerSettings.FileIn(_game), "{ \"abyssPlayer\": 9 }");

        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        Assert.StartsWith("settings/player.json could not be read, so it is left as it is: ", settings.Problem, StringComparison.Ordinal);

        settings.Company = "Abyss Samples";
        settings.Save();
        settings.SetIcon("art/logo.png");
        Assert.Equal("{ \"abyssPlayer\": 9 }", File.ReadAllText(PlayerSettings.FileIn(_game)));
    }

    /// <summary>The editor's own scene, with no game, has no settings to show or write.</summary>
    [Fact]
    public void WithNoGameThereAreNoSettings()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        ProjectSettingsViewModel settings = editor.ProjectSettings;
        settings.Reload();

        string before = File.ReadAllText(PlayerSettings.FileIn(_game));
        Assert.False(settings.HasGame);
        settings.Company = "Nobody";
        settings.Save();
        Assert.False(settings.SetIcon(Path.Combine(Assets, "art", "logo.png")));
        Assert.Equal(before, File.ReadAllText(PlayerSettings.FileIn(_game)));
    }

    /// <summary>
    /// The search finds a category by its name or by any of its fields', and lights the fields it
    /// finds; what is nothing there finds nothing; an empty search finds everything and lights nothing.
    /// </summary>
    [Theory]
    [InlineData("", "Player", "Input", "Layers", "Time", "Multiplayer", "UI", "Localization", "Add-ons", "Shader Variants", "Version Control", "Services")]
    [InlineData("content address", "Add-ons")]
    [InlineData("dlc", "Add-ons")]
    [InlineData("online project", "Services")]
    [InlineData("variant", "Shader Variants")]
    [InlineData("switch", "Shader Variants")]
    [InlineData("user layer", "Layers")]
    [InlineData("fixed timestep", "Time")]
    [InlineData("scale", "Input", "Time", "UI")]
    [InlineData("theme", "UI")]
    [InlineData("reference resolution", "UI")]
    [InlineData("listen", "Input")]
    [InlineData("Dead Zone", "Input")]
    [InlineData("input", "Input")]
    [InlineData("play", "Player", "Multiplayer")]
    [InlineData("connect automatically", "Multiplayer")]
    [InlineData("join", "Multiplayer")]
    [InlineData("COPYRIGHT", "Player")]
    [InlineData("  icon ", "Player")]
    [InlineData("notices", "Player")]
    [InlineData("sorting", "Layers")]
    [InlineData("axis", "Layers")]
    [InlineData("default", "Player", "Layers", "Localization")]
    [InlineData("translation", "Localization")]
    [InlineData("missing strings", "Localization")]
    [InlineData("quality")]
    public void TheSearchFindsCategoriesByTheirFields(string search, params string[] expected)
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Search = search;

        Assert.Equal(expected, settings.Categories);
        Assert.Equal(search.Trim().Length > 0 && "Copyright".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase), settings.Found("Copyright"));
    }

    /// <summary>
    /// Declared pages follow the engine's as a tree: each under its page a step further in, in the
    /// order of their titles, a page under one not declared or under pages leading back to it at the
    /// top. Folded, the pages under one are hidden from the list, though still categories; searching,
    /// a page found is shown with the pages above it, none folded.
    /// </summary>
    [Fact]
    public void DeclaredPagesAreATreeThatFolds()
    {
        ProjectSettingsViewModel settings = Editor().ProjectSettings;
        settings.Declared = () =>
        [
            new DeclaredPage("purchases-google-play", "Google Play", "purchases", ["Key"]),
            new DeclaredPage("purchases", "Purchases", null, ["Products"]),
            new DeclaredPage("purchases-app-store", "App Store", "purchases", ["Shared Secret"]),
            new DeclaredPage("purchases-google-play-tracks", "Tracks", "purchases-google-play", ["Track"]),
            new DeclaredPage("physics-2d", "Physics 2D", null, ["Gravity"]),
            new DeclaredPage("lost", "Lost", "gone", ["Lost"]),
            new DeclaredPage("a", "Loop A", "b", []),
            new DeclaredPage("b", "Loop B", "a", []),
        ];

        Assert.Equal(
            [
                ("a", 0, false, true), ("b", 0, false, true), ("lost", 0, false, false), ("physics-2d", 0, false, false), ("purchases", 0, true, false),
                ("purchases-app-store", 1, false, false), ("purchases-google-play", 1, true, false), ("purchases-google-play-tracks", 2, false, false),
            ],
            Declared(settings));
        Assert.Equal(ProjectSettingsViewModel.PlayerCategory, settings.Rows[0].Key);
        Assert.Equal(["purchases-google-play", "purchases-app-store", "purchases-google-play-tracks"], settings.PagesUnder("purchases"));

        settings.Fold("purchases-google-play");
        Assert.True(settings.IsFolded("purchases-google-play"));
        Assert.DoesNotContain(settings.Rows, row => row.Key == "purchases-google-play-tracks");
        Assert.Contains("purchases-google-play-tracks", settings.Categories);

        settings.Search = "track";
        Assert.Equal([("purchases", 0, true, false), ("purchases-google-play", 1, true, false), ("purchases-google-play-tracks", 2, false, false)], Declared(settings));

        settings.Search = string.Empty;
        settings.Fold("purchases-google-play");
        settings.Fold("purchases");
        Assert.Equal(["a", "b", "lost", "physics-2d", "purchases"], Declared(settings).Select(row => row.Key));
    }

    /// <summary>The declared pages' rows: each by its key, how far in it is, whether pages are under it and whether it has no fields.</summary>
    private static List<(string Key, int Depth, bool Parenting, bool Empty)> Declared(ProjectSettingsViewModel settings) =>
        [.. settings.Rows.Where(row => char.IsLower(row.Key[0])).Select(row => (row.Key, row.Depth, row.Parenting, row.Empty))];

    /// <summary>The Build Settings window, saving its scenes, leaves Player's file as it is.</summary>
    [Fact]
    public void BuildSettingsLeavesPlayersFileAsItIs()
    {
        EditorViewModel editor = Editor();
        editor.BuildSettings.Reload();
        editor.ProjectSettings.Product = "Orbit 2";
        editor.ProjectSettings.Save();
        string player = File.ReadAllText(PlayerSettings.FileIn(_game));

        editor.BuildSettings.Toggle(0);

        Assert.False(Assert.Single(BuildSettings.Read(_game).Scenes).Enabled);
        Assert.Equal(player, File.ReadAllText(PlayerSettings.FileIn(_game)));
        Assert.Equal(("Orbit 2", 1920), (Written.Product, Written.Width));
    }

    /// <summary>The game's profile of <paramref name="id"/>, as <c>build.json</c> says it now.</summary>
    private BuildProfile WrittenProfile(string id) => BuildSettings.Read(_game).Profiles!.Single(profile => profile.Id == id);

    /// <summary>
    /// Shown for a profile, Player is its file with the profile's fields over it, and the profile's platform's tab: a
    /// change saved is the profile's own, written with Build Settings' and marked, Player's file left as it is; a
    /// change of Player's own reaches the profile where it sets nothing of its own; reverted, a field is Player's again.
    /// </summary>
    [Fact]
    public void AProfilesChangesAreItsOwnAndRevertToPlayers()
    {
        EditorViewModel editor = Editor();
        editor.BuildSettings.Reload();
        ProjectSettingsViewModel settings = editor.ProjectSettings;
        string player = File.ReadAllText(PlayerSettings.FileIn(_game));
        BuildProfile android = editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Android.Name);

        settings.PlayerProfile = android.Id;
        Assert.Same(android, settings.ShownProfile);
        Assert.Equal(GamePlatform.Android, settings.PlayerPlatform);
        Assert.False(settings.Overrides(PlayerField.Product));

        settings.Product = "Orbit Demo";
        settings.SetAndroidPackage("net.nullsoftware.orbit.demo");
        settings.Save();

        Assert.Equal(player, File.ReadAllText(PlayerSettings.FileIn(_game)));
        Assert.True(settings.Overrides(PlayerField.Product));
        Assert.True(settings.Overrides(PlayerField.Width, PlayerField.AndroidPackage));
        Assert.False(settings.Overrides(PlayerField.Width, PlayerField.Height));
        Assert.Equal([PlayerField.AndroidPackage, PlayerField.Product], WrittenProfile(android.Id).Player.Fields);
        Assert.Equal(("Orbit Demo", 1920), (Written.For(WrittenProfile(android.Id)).Product, Written.For(WrittenProfile(android.Id)).Width));

        settings.PlayerProfile = null;
        Assert.Equal(("Orbit", string.Empty), (settings.Product, settings.AndroidPackage));
        Assert.False(settings.Overrides(PlayerField.Product));
        settings.Width = 1280;
        settings.Save();

        settings.PlayerProfile = android.Id;
        Assert.Equal(("Orbit Demo", 1280), (settings.Product, settings.Width));

        settings.Revert(PlayerField.Product);
        Assert.Equal("Orbit", settings.Product);
        Assert.False(settings.Overrides(PlayerField.Product));
        Assert.Equal([PlayerField.AndroidPackage], WrittenProfile(android.Id).Player.Fields);
        Assert.Equal(("Orbit", 1280), (Written.Product, Written.Width));
    }

    /// <summary>
    /// A store's number a build took is raised where the build took it from: its profile's own where it sets one,
    /// Player's otherwise; Player is shown after as it was.
    /// </summary>
    [Fact]
    public void AStoresNumberIsRaisedWhereTheBuildTookIt()
    {
        EditorViewModel editor = Editor();
        editor.BuildSettings.Reload();
        ProjectSettingsViewModel settings = editor.ProjectSettings;
        BuildProfile android = editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Android.Name);
        BuildProfile ios = editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.IOS.Name);
        settings.PlayerProfile = android.Id;
        settings.SetAndroidVersionCode("40");
        settings.Save();
        settings.PlayerProfile = null;

        settings.RaiseAndroidVersionCode(40, android.Copy(android.Id, android.Name));
        settings.RaiseIOSBuildNumber(3, ios.Copy(ios.Id, ios.Name));

        Assert.Equal(41, Written.For(WrittenProfile(android.Id)).AndroidVersionCode);
        Assert.Null(Written.AndroidVersionCode);
        Assert.Equal(4, Written.IOSBuildNumber);
        Assert.Equal(0, WrittenProfile(ios.Id).Player.Count);
        Assert.Null(settings.PlayerProfile);
        Assert.Null(settings.ShownProfile);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
