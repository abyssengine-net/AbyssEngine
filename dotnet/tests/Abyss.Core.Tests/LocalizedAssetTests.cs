using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// Localized assets: the file, the language each file is shown in and what one with none falls back
/// to, and the world showing the file of the language in use as it changes, as packs come and go and
/// as the editor plays the game without an add-on.
/// </summary>
public sealed class LocalizedAssetTests : IDisposable
{
    private static readonly AssetGuid Flag = new(Guid.Parse("3c1d6a0e9b2f4c7d8e5a1b0c9d8e7f60"));
    private static readonly AssetGuid FlagRu = new(Guid.Parse("4d2e7b1f0c3a4d8e9f6b2c1d0e9f8a71"));
    private static readonly AssetGuid Localized = new(Guid.Parse("5e3f8c2a1d4b4e9f0a7c3d2e1f0a9b82"));

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-localized-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LocalizedAssetTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    /// <summary>A file read back as it was written, its identities with it, or without them as a pack keeps it; what it is, by its default.</summary>
    [Fact]
    public void ALocalizedAssetsFileIsReadAsItIsWritten()
    {
        var asset = new LocalizedAsset(new LocalizedFile("ui/flag.png", Flag));
        asset.Languages["ru"] = new LocalizedFile("ui/flag-ru.png", FlagRu);
        asset.Languages["pt-BR"] = new LocalizedFile("ui/flag-br.png", AssetGuid.None);

        string json = asset.ToJson();
        Assert.Contains("\"abyssLocalized\": 1", json, StringComparison.Ordinal);
        LocalizedAsset read = LocalizedAsset.Parse(json);
        Assert.Equal(asset.Default, read.Default);
        Assert.Equal(asset.Languages, read.Languages);
        Assert.Equal(json, read.ToJson());
        Assert.Equal(LocalizedKind.Image, read.Kind);

        string packed = asset.ToJson(ids: false);
        Assert.DoesNotContain("ids", packed, StringComparison.Ordinal);
        Assert.Equal(("ui/flag.png", AssetGuid.None), (LocalizedAsset.Parse(packed).Default.Path, LocalizedAsset.Parse(packed).Default.Id));

        // Its kind is its default's; a file of another kind, or a localized asset, is not one of its files.
        Assert.Equal(LocalizedKind.Sound, LocalizedAsset.KindOf("voices/intro.ogg"));
        Assert.Equal(LocalizedKind.Font, LocalizedAsset.KindOf("fonts/Inter.ttf"));
        Assert.Null(LocalizedAsset.KindOf("scenes/Main.scene"));
        Assert.Null(asset.WhyNot("ui/flag-de.jpg"));
        Assert.Contains("is a sound, and this is a localized image", asset.WhyNot("voices/intro.ogg"), StringComparison.Ordinal);
        Assert.Contains("a localized asset itself", asset.WhyNot("ui/other.localized"), StringComparison.Ordinal);
        Assert.Contains("not an image, a sound or a font", asset.WhyNot("notes.txt"), StringComparison.Ordinal);
        Assert.True(LocalizedAsset.Is("ui/Flag.LOCALIZED"));
    }

    /// <summary>What is not a localized asset's file is refused, saying why.</summary>
    [Theory]
    [InlineData("not json", "not a localized asset")]
    [InlineData("""{ "languages": {} }""", "names no default")]
    [InlineData("""{ "default": "" }""", "names no default")]
    [InlineData("""{ "abyssLocalized": 2, "default": "a.png" }""", "this build reads version 1 alone")]
    [InlineData("""{ "default": "a.png", "languages": { "ru": "" } }""", "\"ru\" names no file")]
    [InlineData("""[ 1 ]""", "not an object")]
    public void WhatIsNotALocalizedAssetIsRefused(string text, string said)
    {
        FormatException refused = Assert.Throws<FormatException>(() => LocalizedAsset.Parse(text));
        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A language shows its own file, else the file of the shorter code, else the default, as a string
    /// does; of those a file that is not there is passed over, and with the default not there either,
    /// any language's that is.
    /// </summary>
    [Fact]
    public void ALanguageWithNoFileFallsBackAsAStringDoes()
    {
        Assert.Equal(["pt-BR", "pt", "en"], LocalizedAsset.Chain("pt-BR", "en"));
        Assert.Equal(["en"], LocalizedAsset.Chain("en", "en"));
        Assert.Equal(["zh-Hant-TW", "zh-Hant", "zh"], LocalizedAsset.Chain("zh-Hant-TW", null));

        var asset = new LocalizedAsset(new LocalizedFile("flag.png", Flag));
        asset.Languages["pt"] = new LocalizedFile("flag-pt.png", AssetGuid.None);
        asset.Languages["ru"] = new LocalizedFile("flag-ru.png", FlagRu);
        bool Every(string _) => true;

        Assert.Equal("flag-pt.png", asset.FileFor("pt-BR", "en", Every));
        Assert.Equal("flag-ru.png", asset.FileFor("ru", "en", Every));
        Assert.Equal("flag.png", asset.FileFor("de", "en", Every));
        Assert.Equal("flag.png", asset.FileFor(null, null, Every));
        Assert.Equal("flag.png", asset.FileFor("ru", "en", file => file != "flag-ru.png"));
        Assert.Equal("flag-ru.png", asset.FileFor("de", "en", file => file == "flag-ru.png"));
        Assert.Equal("flag.png", asset.FileFor("ru", "en", _ => false));
    }

    /// <summary>
    /// A world given a project's localized asset shows its default, its own image under its own path;
    /// the language set to one with a file of its own, that file, in place under the same id; and back.
    /// </summary>
    [Fact]
    public void AWorldShowsTheFileOfTheLanguageInUse()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "ui"));
        File.WriteAllBytes(Path.Combine(assets, "ui", "flag.png"), Png(4));
        File.WriteAllBytes(Path.Combine(assets, "ui", "flag-ru.png"), Png(8));
        var asset = new LocalizedAsset(new LocalizedFile("ui/flag.png", Flag));
        asset.Languages["ru"] = new LocalizedFile("ui/flag-ru.png", FlagRu);
        File.WriteAllText(Path.Combine(assets, "ui", "flag.localized"), asset.ToJson());

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        world.UseLocalized([("ui/flag.localized", Localized, asset)]);
        Assert.Equal("ui/flag.png", world.LocalizedFileOf("ui/flag.localized"));

        ImageId image = world.LoadImage("ui/flag.localized");
        Assert.Equal("ui/flag.localized", world.PathOf(image));
        Until(world, () => Width(world, image) == 4);

        world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        world.Localization.Preview(Language.Of("ru"));
        Assert.Equal("ui/flag-ru.png", world.LocalizedFileOf("ui/flag.localized"));
        Until(world, () => Width(world, image) == 8);
        Assert.Equal(image, world.LoadImage("ui/flag.localized"));

        world.Localization.Preview(Language.Of("en"));
        Until(world, () => Width(world, image) == 4);

        // One no longer given shows its default, and is known by no file.
        world.Localization.Preview(Language.Of("ru"));
        world.UseLocalized([]);
        Assert.Null(world.LocalizedFileOf("ui/flag.localized"));
        Until(world, () => Width(world, image) == 4);
    }

    /// <summary>
    /// A built game's localized assets are its packs': a file a language shows is one a pack mounted
    /// holds, so Russian shows the default until the pack of the Russian file is mounted, and again once
    /// it is taken away.
    /// </summary>
    [Fact]
    public void ABuiltGameShowsAFileOnceAPackHoldsIt()
    {
        var asset = new LocalizedAsset(new LocalizedFile("ui/flag.png", AssetGuid.None));
        asset.Languages["ru"] = new LocalizedFile("ui/flag-ru.png", AssetGuid.None);
        string main = Pack("game.abypack", asset, "ui/flag.png");
        string russian = Pack("flags-ru.abypack", asset, "ui/flag-ru.png");

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName) });
        _worlds.Add(world);
        world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        world.Localization.Preview(Language.Of("ru"));
        Assert.Null(world.LocalizedFileOf("ui/flag.localized"));

        world.MountPack(main);
        Assert.Equal("ui/flag.png", world.LocalizedFileOf("ui/flag.localized"));
        world.MountPack(russian);
        Assert.Equal("ui/flag-ru.png", world.LocalizedFileOf("ui/flag.localized"));
        world.UnmountPack(russian);
        Assert.Equal("ui/flag.png", world.LocalizedFileOf("ui/flag.localized"));
        world.UnmountPack(main);
        Assert.Null(world.LocalizedFileOf("ui/flag.localized"));
    }

    /// <summary>
    /// As the editor plays the game as a new player, a localized asset of an add-on group shows what a
    /// pack attached would hold: its default with none of the group's languages attached, and the
    /// Russian file once the Russian add-on is, which lists it.
    /// </summary>
    [Fact]
    public void PlayedWithoutItsAddOnALanguageShowsWhatIsAttached()
    {
        var asset = new LocalizedAsset(new LocalizedFile("flags/flag.png", Flag));
        asset.Languages["ru"] = new LocalizedFile("flags/flag-ru.png", FlagRu);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Directory.CreateDirectory(Path.Combine(_root, "played")).FullName) });
        _worlds.Add(world);
        world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        world.UseLocalized([("flags/flag.localized", Localized, asset)]);
        world.Localization.Preview(Language.Of("ru"));
        Assert.Equal("flags/flag-ru.png", world.LocalizedFileOf("flags/flag.localized"));

        AddOn english = AddOnOf("en");
        AddOn russian = AddOnOf("ru");
        world.SimulateAddOns(new AddOnList(AssetGuid.None, [english, russian]), attached: false, bytesPerSecond: 0);
        Assert.Equal("flags/flag.png", world.LocalizedFileOf("flags/flag.localized"));

        world.AttachSimulated(russian.Name);
        Assert.Equal("flags/flag-ru.png", world.LocalizedFileOf("flags/flag.localized"));
        world.DetachSimulated(russian.Name);
        world.AttachSimulated(english.Name);
        Assert.Equal("flags/flag.png", world.LocalizedFileOf("flags/flag.localized"));

        world.SimulateAddOns(null, attached: false, bytesPerSecond: 0);
        Assert.Equal("flags/flag-ru.png", world.LocalizedFileOf("flags/flag.localized"));
    }

    /// <summary>A language's add-on of the Flags group, its catalog listing the localized asset, as the build lists it.</summary>
    private static AddOn AddOnOf(string language) =>
        new(AddOn.NameOf("Flags", language), $"flags-{language}.abypack", 100, string.Empty)
        {
            Language = language,
            Group = "Flags",
            Catalog = AssetCatalog.Parse($$"""{ "abyssCatalog": 1, "assets": [ { "path": "flags/flag.localized", "id": "{{Localized}}" } ] }"""),
        };

    /// <summary>A pack holding the localized asset, listed in its catalog, and one of its files, its bytes no image's.</summary>
    private string Pack(string name, LocalizedAsset asset, string file)
    {
        string at = Path.Combine(_root, name);
        using PackWriter writer = PackWriter.Create(at, new AssetGuid(Guid.NewGuid()));
        writer.Add(Localized, 0, PackEntryKind.Localized, "ui/flag.localized", System.Text.Encoding.UTF8.GetBytes(asset.ToJson(ids: false)));
        writer.Add(new AssetGuid(Guid.NewGuid()), 0, PackEntryKind.Image, file, [1, 2, 3]);
        writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(
            $$"""{ "abyssCatalog": 1, "assets": [ { "path": "ui/flag.localized", "id": "{{Localized}}" } ] }"""));
        writer.Finish();
        return at;
    }

    /// <summary>How wide an image is now; 0 while nothing is in it.</summary>
    private static int Width(World world, ImageId image)
    {
        try
        {
            return world.PixelsOf(image).Width;
        }
        catch (Abyss.Native.AbyssException)
        {
            return 0;
        }
    }

    /// <summary>Runs the world's frames until <paramref name="done"/>, or long enough that it never will.</summary>
    private static void Until(World world, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it did not happen in 20 s");
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }
    }

    /// <summary>A PNG <paramref name="size"/> by <paramref name="size"/>, red.</summary>
    private static byte[] Png(int size)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < size; x++)
            {
                raw.Write([255, 0, 0, 255]);
            }
        }

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8;
        header[9] = 6;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        png.Write(typed);
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in typed)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(length, crc ^ 0xFFFFFFFFu);
        png.Write(length);
    }
}
