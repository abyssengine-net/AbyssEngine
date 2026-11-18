namespace Abyss.Core.Tests;

/// <summary>
/// A texture's platform overrides, as its sidecar keeps them: none until a platform's tab overrides
/// the Default, which writes nothing; each override written with what it says that nothing said
/// would not, read back as the project is opened again beside the texture's other settings and kept
/// as they are written again; applied over the Default's for its platform alone; and what cannot be
/// read said in the notes.
/// </summary>
public sealed class TexturePlatformsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-texture-platforms-{Guid.NewGuid():N}");

    public TexturePlatformsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        File.WriteAllBytes(Path.Combine(_root, "textures", "wall.png"), [0x89, 0x50, 0x4E, 0x47]);
    }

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

    private string SidecarPath => Path.Combine(_root, "textures", "wall.png") + AssetDatabase.Sidecar;

    /// <summary>
    /// No platform overrides a texture until one's tab does, and its sidecar says nothing of them; an
    /// override is written with only what it says that nothing said would not, read back as the
    /// project is opened again with the texture's own settings beside it, and kept as those are
    /// written again; none again takes them away.
    /// </summary>
    [Fact]
    public void OverridesAreWrittenAndReadBack()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("textures/wall.png");
        Assert.True(database.PlatformsOf("textures/wall.png").SaysNothing);
        Assert.DoesNotContain("platforms", File.ReadAllText(SidecarPath), StringComparison.Ordinal);

        var platforms = TexturePlatforms.None
            .With(TexturePlatform.Android, new TextureOverride(1024, ImportCompression.HighQuality, ImportFormat.Astc6x6))
            .With(TexturePlatform.Web, new TextureOverride(512, ImportCompression.Default))
            .With(TexturePlatform.IOS, new TextureOverride(2048, ImportCompression.Default, ImportFormat.Astc4x4));
        Assert.True(database.SetPlatforms("textures/wall.png", platforms));
        string written = File.ReadAllText(SidecarPath);
        Assert.Contains("\"android\": {", written, StringComparison.Ordinal);
        Assert.Contains("\"ios\": {", written, StringComparison.Ordinal);
        Assert.Contains("\"format\": \"astc4x4\"", written, StringComparison.Ordinal);
        Assert.Contains("\"format\": \"astc6x6\"", written, StringComparison.Ordinal);
        Assert.Contains("\"compression\": \"highquality\"", written, StringComparison.Ordinal);
        Assert.Contains("\"maxSize\": 512", written, StringComparison.Ordinal);
        Assert.DoesNotContain("desktop", written, StringComparison.Ordinal);

        // Its own settings written again keep its platforms.
        var mipless = new ImportSettings(ImportAxes.AsFile, ImportColor.AsFormat, ImportFilter.Point, ImportWrap.Clamp, ImportMipmaps.Off);
        Assert.True(database.Set("textures/wall.png", mipless));

        AssetDatabase reopened = AssetDatabase.Open(_root);
        Assert.Equal(id, reopened.IdOf("textures/wall.png"));
        Assert.Equal(platforms, reopened.PlatformsOf("textures/wall.png"));
        Assert.Equal(mipless, reopened.SettingsOf("textures/wall.png"));
        Assert.Empty(reopened.Notes);

        Assert.True(reopened.SetPlatforms("textures/wall.png", TexturePlatforms.None));
        Assert.DoesNotContain("platforms", File.ReadAllText(SidecarPath), StringComparison.Ordinal);
        Assert.True(AssetDatabase.Open(_root).PlatformsOf("textures/wall.png").SaysNothing);
    }

    /// <summary>
    /// A platform's override takes the place of the Default's Max Size and Compression on that
    /// platform alone, every other setting the Default's, Android's not iOS's; and a texture is
    /// imported for a phone's GPUs on Android and iOS, each with its own tab's Format, and for a
    /// desktop's everywhere else.
    /// </summary>
    [Fact]
    public void AnOverrideAppliesToItsPlatformAlone()
    {
        var settings = new ImportSettings(ImportAxes.AsFile, ImportColor.Linear, ImportFilter.Point, ImportWrap.Clamp, MaxSize: 4096, Compression: ImportCompression.LowQuality);
        TexturePlatforms platforms = TexturePlatforms.None.With(TexturePlatform.Android, new TextureOverride(256, ImportCompression.Uncompressed, ImportFormat.Astc8x8));

        Assert.Equal(settings with { MaxSize = 256, Compression = ImportCompression.Uncompressed }, platforms.Apply(settings, TexturePlatform.Android));
        Assert.Equal(settings, platforms.Apply(settings, TexturePlatform.Desktop));
        Assert.Equal(settings, platforms.Apply(settings, TexturePlatform.Web));
        Assert.Equal(settings, platforms.Apply(settings, TexturePlatform.IOS));

        Assert.Equal(new ImportTarget(ImportGpu.Mobile, ImportFormat.Astc8x8), platforms.TargetFor(TexturePlatform.Android));
        Assert.Equal(new ImportTarget(ImportGpu.Mobile, ImportFormat.Automatic), TexturePlatforms.None.TargetFor(TexturePlatform.Android));
        Assert.Equal(ImportTarget.Desktop, platforms.TargetFor(TexturePlatform.Web));
        Assert.Equal(new ImportTarget(ImportGpu.Mobile, ImportFormat.Automatic), platforms.TargetFor(TexturePlatform.IOS));
        TexturePlatforms both = platforms.With(TexturePlatform.IOS, new TextureOverride(512, ImportCompression.Default, ImportFormat.Astc4x4));
        Assert.Equal(new ImportTarget(ImportGpu.Mobile, ImportFormat.Astc4x4), both.TargetFor(TexturePlatform.IOS));
        Assert.Equal(new ImportTarget(ImportGpu.Mobile, ImportFormat.Astc8x8), both.TargetFor(TexturePlatform.Android));
        Assert.Equal(settings with { MaxSize = 512, Compression = ImportCompression.Default }, both.Apply(settings, TexturePlatform.IOS));
        Assert.False(both.SaysNothing);
        Assert.True(TexturePlatforms.None.With(TexturePlatform.IOS, TextureOverride.Of(settings)).With(TexturePlatform.IOS, null).SaysNothing);
        Assert.Equal([TexturePlatform.Android, TexturePlatform.IOS], Enum.GetValues<TexturePlatform>().Where(TexturePlatforms.IsPhone));
        Assert.Equal(["Desktop", "Web", "Android", "iOS"], Enum.GetValues<TexturePlatform>().Select(TexturePlatforms.Shown));

        Assert.Equal(new TextureOverride(4096, ImportCompression.LowQuality), TextureOverride.Of(settings));
        Assert.Null(platforms.With(TexturePlatform.Android, null).For(TexturePlatform.Android));
    }

    /// <summary>
    /// What picks a phone's ASTC block is one of its pixel settings for a phone — its compression at
    /// every quality, a sprite's type, a normal map's and a nearest-texel filter — and none for a
    /// desktop, whose formats it does not change.
    /// </summary>
    [Fact]
    public void APhonesPixelSettingsKeepWhatPicksItsBlock()
    {
        var mobile = new ImportTarget(ImportGpu.Mobile, ImportFormat.Automatic);
        var plain = new ImportSettings(ImportAxes.AsFile, ImportColor.AsFormat, ImportFilter.Default, ImportWrap.Default);
        ImportSettings sprite = plain with { TextureType = ImportTextureType.Sprite };
        ImportSettings point = plain with { Filter = ImportFilter.Point };
        ImportSettings low = plain with { Compression = ImportCompression.LowQuality };

        foreach (ImportSettings changed in (ImportSettings[])[sprite, point, low])
        {
            Assert.Equal(plain.PixelSettings(), changed.PixelSettings(ImportTarget.Desktop));
            Assert.NotEqual(plain.PixelSettings(mobile), changed.PixelSettings(mobile));
        }

        Assert.Equal(plain.PixelSettings(mobile), (plain with { Compression = ImportCompression.NormalQuality }).PixelSettings(mobile));
        Assert.Equal(plain.PixelSettings(mobile), (plain with { Filter = ImportFilter.Trilinear }).PixelSettings(mobile));
    }

    /// <summary>
    /// A platform this build does not name, an override that is not an object, and a value it cannot
    /// read are each said in the notes and left out, the rest of the texture's platforms read; a
    /// Format on a desktop's tab is no Format.
    /// </summary>
    [Fact]
    public void WhatCannotBeReadIsSaidAndLeftOut()
    {
        AssetGuid id = AssetDatabase.Open(_root).IdOf("textures/wall.png");
        File.WriteAllText(SidecarPath, $$"""
            {
              "version": {{AssetDatabase.SidecarVersion}},
              "guid": "{{id}}",
              "import": {
                "platforms": {
                  "android": { "maxSize": 300, "compression": "fine", "format": "astc4x4" },
                  "desktop": { "maxSize": 512, "format": "astc8x8" },
                  "toaster": { "maxSize": 64 },
                  "web": 12
                }
              }
            }
            """);

        AssetDatabase database = AssetDatabase.Open(_root);
        TexturePlatforms read = database.PlatformsOf("textures/wall.png");
        Assert.Equal(new TextureOverride(0, ImportCompression.Default, ImportFormat.Astc4x4), read.Android);
        Assert.Equal(new TextureOverride(512, ImportCompression.Default), read.Desktop);
        Assert.Null(read.Web);
        Assert.Contains(database.Notes, note => note.Contains("maxSize of 300", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("compression of \"fine\"", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("toaster", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("overrides web with 12", StringComparison.Ordinal));
    }
}
