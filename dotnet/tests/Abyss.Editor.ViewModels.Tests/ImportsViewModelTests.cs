using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Several images' import settings edited at once: the first image's read, a dash where any other
/// differs, a change made to every one, and Apply and Revert for all of them.
/// </summary>
public sealed class ImportsViewModelTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-imports-vm-{Guid.NewGuid():N}", "assets");

    public ImportsViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sprites"));
        foreach (string name in new[] { "knight", "bandit", "dust", "flash", "tiles", "sky", "wall", "door" })
        {
            File.WriteAllBytes(Path.Combine(_root, "sprites", $"{name}.png"), [1, 2, 3]);
        }

        File.WriteAllText(Path.Combine(_root, "sprites", "level.gltf"), "not really a model");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static ImportsViewModel Images(AssetDatabase database, params string[] names) =>
        new([.. names.Select(name => new ImportViewModel(database, $"sprites/{name}.png", AssetFlavor.Image))]);

    /// <summary>
    /// The settings read the first image's, and differ where any other image's do: a filter one of
    /// them was given, and none where they agree; one image alone differs from nothing.
    /// </summary>
    [Fact]
    public void TheFirstImagesSettingsAreShownAndADashWhereAnotherDiffers()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        var pointed = new ImportViewModel(database, "sprites/bandit.png", AssetFlavor.Image) { Filter = ImportFilter.Point };
        Assert.True(pointed.Save());

        ImportsViewModel images = Images(database, "knight", "bandit");
        Assert.Equal(("sprites/knight.png", "2 texture importers", 2), (images.Path, images.Kind, images.Count));
        Assert.Equal(ImportFilter.Bilinear, images.FilterShown);
        Assert.True(images.Differs(TextureSetting.Filter));
        Assert.False(images.Differs(TextureSetting.TextureType));
        Assert.False(images.Differs(TextureSetting.Wrap));
        Assert.False(images.Changed);
        Assert.False(new ImportViewModel(database, "sprites/bandit.png", AssetFlavor.Image).Differs(TextureSetting.Filter));
    }

    /// <summary>
    /// A setting changed is changed in every image, each taking what its own setter takes with it - a
    /// sprite its mipmaps off and its edges clamped - and nothing is written until Apply, which writes
    /// every one and says so; a dash goes once they agree.
    /// </summary>
    [Fact]
    public void AChangeIsMadeToEveryImageAndApplyWritesEachOne()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        ImportsViewModel images = Images(database, "knight", "bandit", "dust");
        images.Filter = ImportFilter.Point;
        images.Files[1].Filter = ImportFilter.Trilinear;
        Assert.True(images.Differs(TextureSetting.Filter));

        images.TextureType = ImportTextureType.Sprite;
        images.Filter = ImportFilter.Point;
        Assert.All(images.Files, file => Assert.Equal((ImportTextureType.Sprite, ImportFilter.Point, false, ImportWrap.Clamp), (file.TextureType, file.Filter, file.GenerateMipmaps, file.Wrap)));
        Assert.False(images.Differs(TextureSetting.Filter));
        Assert.True(images.Changed && images.Apply.CanExecute(null));
        Assert.Empty(images.Note);
        Assert.True(database.SettingsOf("sprites/knight.png").SaysNothing, "nothing written before Apply");

        images.Apply.Execute(null);
        foreach (string name in new[] { "knight", "bandit", "dust" })
        {
            ImportSettings written = database.SettingsOf($"sprites/{name}.png");
            Assert.Equal((ImportTextureType.Sprite, ImportFilter.Point), (written.TextureType, written.Filter));
        }

        Assert.False(images.Changed || images.Apply.CanExecute(null));
        Assert.Empty(images.Note);
    }

    /// <summary>Sprite Mode shows once every image is a sprite, and its Pixels Per Unit is set in each and differs where they do.</summary>
    [Fact]
    public void SpriteModeShowsWhenEveryImageIsASprite()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        ImportsViewModel images = Images(database, "knight", "bandit");
        images.Files[0].TextureType = ImportTextureType.Sprite;
        Assert.False(images.ShowsSpriteMode, "one is no sprite");
        Assert.True(images.Differs(TextureSetting.TextureType));

        images.TextureType = ImportTextureType.Sprite;
        Assert.True(images.ShowsSpriteMode);
        images.PixelsPerUnit = 16f;
        images.SpriteMode = SpriteMode.Multiple;
        Assert.All(images.Files, file => Assert.Equal((16f, SpriteMode.Multiple), (file.PixelsPerUnit, file.SpriteMode)));

        images.Files[1].PixelsPerUnit = 32f;
        Assert.True(images.Differs(TextureSetting.PixelsPerUnit));
        Assert.False(images.Differs(TextureSetting.SpriteMode));
    }

    /// <summary>Revert puts every image's controls back to what its file says.</summary>
    [Fact]
    public void RevertPutsEveryImageBack()
    {
        ImportsViewModel images = Images(AssetDatabase.Open(_root), "knight", "bandit");
        images.MaxSize = 512;
        images.Compression = ImportCompression.Uncompressed;
        Assert.True(images.Changed);

        images.Revert.Execute(null);
        Assert.False(images.Changed);
        Assert.All(images.Files, file => Assert.Equal((ImportSettings.DefaultMaxSize, ImportCompression.NormalQuality), (file.MaxSize, file.Compression)));
        Assert.Equal(string.Empty, images.Note);
    }

    /// <summary>The images are named as the Project panel names them, the first six and how many more.</summary>
    [Fact]
    public void TheImagesAreNamedTheFirstSixAndHowManyMore()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Equal("knight, bandit", Images(database, "knight", "bandit").NamesShown());
        Assert.Equal(
            "knight, bandit, dust, flash, tiles, sky and 2 more",
            Images(database, "knight", "bandit", "dust", "flash", "tiles", "sky", "wall", "door").NamesShown());
    }

    /// <summary>Fewer than two, or a file that is no image, is not several images.</summary>
    [Fact]
    public void FewerThanTwoOrAFileThatIsNoImageIsRefused()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Throws<ArgumentException>(() => Images(database, "knight"));
        Assert.Throws<ArgumentException>(() => new ImportsViewModel(
            [new ImportViewModel(database, "sprites/knight.png", AssetFlavor.Image), new ImportViewModel(database, "sprites/level.gltf", AssetFlavor.Model)]));
    }

    /// <summary>
    /// Images picked together read a platform's tab as the first one's, differ where any other's
    /// switch, Max Size, Compression or Format does, and are each given what one tab sets: an
    /// override for each, applied together.
    /// </summary>
    [Fact]
    public void ImagesPickedTogetherShareAPlatformsTab()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        ImportsViewModel several = Images(database, "knight", "bandit");
        Assert.False(several.DiffersOn(TexturePlatform.Android, TextureSetting.Override));

        var knight = new ImportViewModel(database, "sprites/knight.png", AssetFlavor.Image);
        knight.SetOverridden(TexturePlatform.Android, true);
        knight.SetFormatOn(TexturePlatform.Android, ImportFormat.Astc8x8);
        Assert.True(knight.Save());

        several = Images(database, "knight", "bandit");
        Assert.True(several.Overridden(TexturePlatform.Android));
        Assert.True(several.DiffersOn(TexturePlatform.Android, TextureSetting.Override));
        Assert.True(several.DiffersOn(TexturePlatform.Android, TextureSetting.Format));
        Assert.False(several.DiffersOn(TexturePlatform.Web, TextureSetting.Override));

        several.SetOverridden(TexturePlatform.Android, true);
        several.SetMaxSizeOn(TexturePlatform.Android, 512);
        Assert.False(several.DiffersOn(TexturePlatform.Android, TextureSetting.Override));
        Assert.False(several.DiffersOn(TexturePlatform.Android, TextureSetting.MaxSize));
        Assert.Equal(2, several.Save());

        AssetDatabase reopened = AssetDatabase.Open(_root);
        Assert.Equal(new TextureOverride(512, ImportCompression.Default, ImportFormat.Astc8x8), reopened.PlatformsOf("sprites/knight.png").Android);
        Assert.Equal(new TextureOverride(512, ImportCompression.Default), reopened.PlatformsOf("sprites/bandit.png").Android);
    }
}
