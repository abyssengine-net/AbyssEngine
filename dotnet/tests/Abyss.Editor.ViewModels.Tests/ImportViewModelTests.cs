using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The importer panel: what a file says about how it should be read, and the Apply button.
/// </summary>
/// <remarks>
/// <b>Apply is the only control in this editor that is not live</b>, and most of these are about
/// that: it writes a file, it cannot be taken back with Ctrl+Z, and it changes nothing on screen
/// until the project is opened again. A panel that let somebody believe otherwise would be worse
/// than one with no importer in it.
/// </remarks>
public sealed class ImportViewModelTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-import-vm-{Guid.NewGuid():N}", "assets");

    public ImportViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.WriteAllBytes(Path.Combine(_root, "textures", "checker.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_root, "models", "pyramid.gltf"), "not really a model");
        File.WriteAllText(Path.Combine(_root, "notes.txt"), "not an asset");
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

    private AssetDatabase Database() => AssetDatabase.Open(_root);

    private ImportViewModel Image(AssetDatabase database) =>
        new(database, "textures/checker.png", AssetFlavor.Image);

    /// <summary>An image is asked the image questions and not the model one.</summary>
    [Fact]
    public void AnImageIsAskedTheImageQuestions()
    {
        ImportViewModel import = Image(Database());

        Assert.True(import.IsImage);
        Assert.False(import.IsModel);
        Assert.True(import.Importable);
    }

    /// <summary>A file the engine cannot read is honest about having nothing to offer.</summary>
    [Fact]
    public void AFileNothingImportsSaysSo()
    {
        var import = new ImportViewModel(Database(), "notes.txt", AssetFlavor.Unknown);

        Assert.False(import.Importable);
        Assert.False(import.Changed);
    }

    /// <summary>Nothing is written until Apply, which is the whole point of it being a button.</summary>
    [Fact]
    public void NothingIsWrittenUntilApply()
    {
        AssetDatabase database = Database();
        ImportViewModel import = Image(database);

        import.Filter = ImportFilter.Point;

        Assert.True(import.Changed);
        Assert.True(import.Apply.CanExecute());
        Assert.True(database.SettingsOf("textures/checker.png").SaysNothing);

        import.Apply.Execute();

        Assert.False(import.Changed);
        Assert.Equal(ImportFilter.Point, database.SettingsOf("textures/checker.png").Filter);
    }

    /// <summary>
    /// Per Axis starts down as the one wrap was and says it, so down is its own; a wrap both ways
    /// again says nothing of down, and a type picked starts it as that type does.
    /// </summary>
    [Fact]
    public void PerAxisSaysDownApartFromAcross()
    {
        AssetDatabase database = Database();
        ImportViewModel import = Image(database);

        import.WrapMode = TextureWrapMode.Clamp;
        Assert.Equal((ImportWrap.Clamp, ImportWrap.Default, ImportWrap.Clamp), (import.Wrap, import.WrapV, import.WrapVShown));

        import.WrapMode = TextureWrapMode.PerAxis;
        Assert.Equal((TextureWrapMode.PerAxis, ImportWrap.Clamp, ImportWrap.Clamp), (import.WrapMode, import.WrapShown, import.WrapV));
        import.WrapV = ImportWrap.Repeat;
        import.Apply.Execute();
        Assert.Equal((ImportWrap.Clamp, ImportWrap.Repeat), (Database().SettingsOf("textures/checker.png").Wrap, Database().SettingsOf("textures/checker.png").WrapV));
        Assert.Equal(TextureWrapMode.PerAxis, Image(Database()).WrapMode);

        import.WrapMode = TextureWrapMode.Mirror;
        Assert.Equal((TextureWrapMode.Mirror, ImportWrap.Mirror, ImportWrap.Default), (import.WrapMode, import.Wrap, import.WrapV));

        import.WrapMode = TextureWrapMode.PerAxis;
        import.TextureType = ImportTextureType.Sprite;
        Assert.Equal((TextureWrapMode.Clamp, ImportWrap.Default), (import.WrapMode, import.WrapV));
    }

    /// <summary>Applied settings are on disk, where the next run of the editor will find them.</summary>
    [Fact]
    public void AppliedSettingsOutliveTheDatabaseThatWroteThem()
    {
        ImportViewModel import = Image(Database());
        import.Color = ImportColor.Linear;
        import.Apply.Execute();

        Assert.Equal(ImportColor.Linear, Database().SettingsOf("textures/checker.png").Color);
    }

    /// <summary>Revert puts the controls back to what the file says.</summary>
    [Fact]
    public void RevertGoesBackToWhatTheFileSays()
    {
        AssetDatabase database = Database();
        ImportViewModel import = Image(database);

        import.Filter = ImportFilter.Point;
        import.Apply.Execute();

        import.Wrap = ImportWrap.Repeat;
        Assert.True(import.Changed);

        import.Revert.Execute();

        Assert.False(import.Changed);
        Assert.Equal(ImportWrap.Default, import.Wrap);
        Assert.Equal(ImportFilter.Point, import.Filter);
    }

    /// <summary>Neither button is offered when there is nothing to apply or revert.</summary>
    [Fact]
    public void NeitherButtonIsOfferedWithNothingToDo()
    {
        ImportViewModel import = Image(Database());

        Assert.False(import.Apply.CanExecute());
        Assert.False(import.Revert.CanExecute());

        import.Filter = ImportFilter.Point;

        Assert.True(import.Apply.CanExecute());
        Assert.True(import.Revert.CanExecute());
    }

    /// <summary>The axis setting is a tick box, because it has two states.</summary>
    [Fact]
    public void TheAxisSettingIsATickBox()
    {
        var import = new ImportViewModel(Database(), "models/pyramid.gltf", AssetFlavor.Model);

        Assert.False(import.ConvertAxes);

        import.ConvertAxes = true;

        Assert.Equal(ImportAxes.Convert, import.Axes);
        Assert.True(import.Changed);
    }

    /// <summary>It says that a change does not show up until the project is opened again.</summary>
    /// <remarks>
    /// <b>A Bevy handle carries the settings it was created with</b> and a reload re-applies those
    /// rather than reading them again, so nothing already loaded can be re-imported in place yet.
    /// Somebody who ticks a box and sees no change has to be told why by the panel.
    /// </remarks>
    [Fact]
    public void ItSaysWhenTheChangeWillBeVisible()
    {
        ImportViewModel import = Image(Database());
        import.Filter = ImportFilter.Point;
        import.Apply.Execute();

        Assert.Contains("next time", import.Note, StringComparison.Ordinal);
    }

    /// <summary>A file it cannot write reports rather than throwing.</summary>
    [Fact]
    public void AFileThatCannotBeWrittenIsReported()
    {
        var import = new ImportViewModel(Database(), "textures/absent.png", AssetFlavor.Image);

        import.Filter = ImportFilter.Point;

        Assert.False(import.Save());
        Assert.NotEmpty(import.Note);
    }

    /// <summary>The identity is shown, because it is the one thing a file has that is invisible.</summary>
    [Fact]
    public void TheIdentityIsShown()
    {
        AssetDatabase database = Database();
        ImportViewModel import = Image(database);

        Assert.Equal(database.IdOf("textures/checker.png").ToString(), import.Identity);
        Assert.Equal(32, import.Identity.Length);
    }

    /// <summary>Selecting a file in the browser is what produces a panel for it.</summary>
    [Fact]
    public void SelectingAFileProducesItsImporter()
    {
        AssetDatabase database = Database();
        var project = new ProjectViewModel();
        project.Scan(_root, database);

        Assert.Null(project.Import);

        project.Selected = project.Entries.First(entry => entry.Path == "assets/textures/checker.png");

        Assert.NotNull(project.Import);
        Assert.Equal("textures/checker.png", project.Import.Path);
        Assert.True(project.Import.IsImage);

        project.Selected = null;
        Assert.Null(project.Import);
    }

    /// <summary>The header says what kind of thing is being inspected, as it does for an entity.</summary>
    [Fact]
    public void TheHeaderSaysWhatKindOfImporterItIs()
    {
        Assert.Equal("texture importer", Image(Database()).Kind);
        Assert.Equal(
            "model importer",
            new ImportViewModel(Database(), "models/pyramid.gltf", AssetFlavor.Model).Kind);
        Assert.Equal(
            "no importer for this kind of file",
            new ImportViewModel(Database(), "notes.txt", AssetFlavor.Unknown).Kind);
    }

    /// <summary>
    /// Selecting another file starts again rather than carrying a half-made edit across.
    /// </summary>
    /// <remarks>
    /// The alternative writes somebody's texture settings into whichever file they clicked next,
    /// which is the kind of bug that is found weeks later by somebody wondering why their model is
    /// inside out.
    /// </remarks>
    [Fact]
    public void AHalfMadeEditDoesNotFollowTheSelection()
    {
        var project = new ProjectViewModel();
        project.Scan(_root, Database());

        project.Selected = project.Entries.First(entry => entry.Path == "assets/textures/checker.png");
        project.Import!.Filter = ImportFilter.Point;

        project.Selected = project.Entries.First(entry => entry.Path == "assets/models/pyramid.gltf");

        Assert.False(project.Import!.Changed);
        Assert.Equal("models/pyramid.gltf", project.Import.Path);
    }

    /// <summary>A browser with no project behind it lists files and offers no importer.</summary>
    /// <remarks>
    /// Which is what the panel did before any of this existed, and is what a folder that could not
    /// be scanned has to fall back to.
    /// </remarks>
    [Fact]
    public void WithoutADatabaseThereIsNoImporter()
    {
        var project = new ProjectViewModel();
        project.Scan(_root);

        project.Selected = project.Entries.First(entry => entry.Path == "assets/textures/checker.png");

        Assert.Null(project.Import);
        Assert.NotEmpty(project.Entries);
    }

    /// <summary>
    /// A platform's tab says the Default's Max Size and Compression until its switch is turned on,
    /// which starts it from them; then it is its own, a phone's Format with it, written by Apply
    /// beside the texture's settings and put back by Revert; and nothing is set on a tab whose switch
    /// is off, nor a Format on any tab but Android's.
    /// </summary>
    [Fact]
    public void APlatformsTabOverridesTheDefaultOnceItsSwitchIsOn()
    {
        AssetDatabase database = Database();
        ImportViewModel import = Image(database);
        import.MaxSize = 1024;
        import.Compression = ImportCompression.HighQuality;
        Assert.True(import.Save());

        Assert.False(import.Overridden(TexturePlatform.Android));
        Assert.Equal(1024u, import.MaxSizeOn(TexturePlatform.Android));
        Assert.Equal(ImportCompression.HighQuality, import.CompressionOn(TexturePlatform.Android));
        import.SetMaxSizeOn(TexturePlatform.Android, 256);
        import.SetFormatOn(TexturePlatform.Android, ImportFormat.Astc4x4);
        Assert.False(import.Changed, "a tab whose switch is off sets nothing");

        import.SetOverridden(TexturePlatform.Android, true);
        Assert.True(import.Changed);
        Assert.Equal(new TextureOverride(1024, ImportCompression.HighQuality), import.Platforms.Android);
        import.SetMaxSizeOn(TexturePlatform.Android, 256);
        import.SetCompressionOn(TexturePlatform.Android, ImportCompression.NormalQuality);
        import.SetFormatOn(TexturePlatform.Android, ImportFormat.Astc5x5);
        Assert.Equal(256u, import.MaxSizeOn(TexturePlatform.Android));
        Assert.Equal(ImportCompression.NormalQuality, import.CompressionOn(TexturePlatform.Android));
        Assert.Equal(ImportFormat.Astc5x5, import.FormatOn(TexturePlatform.Android));
        Assert.Equal(1024u, import.MaxSize); // The Default's stays its own.

        import.SetOverridden(TexturePlatform.Web, true);
        import.SetFormatOn(TexturePlatform.Web, ImportFormat.Astc8x8);
        Assert.Equal(ImportFormat.Automatic, import.FormatOn(TexturePlatform.Web));

        import.Revert.Execute();
        Assert.False(import.Overridden(TexturePlatform.Android));
        Assert.True(database.PlatformsOf("textures/checker.png").SaysNothing);

        import.SetOverridden(TexturePlatform.Android, true);
        import.SetMaxSizeOn(TexturePlatform.Android, 256);
        Assert.True(import.Save());
        Assert.False(import.Changed);
        Assert.Equal(new TextureOverride(256, ImportCompression.HighQuality), AssetDatabase.Open(_root).PlatformsOf("textures/checker.png").Android);
        Assert.Equal(1024u, AssetDatabase.Open(_root).SettingsOf("textures/checker.png").MaxSize);

        import.SetOverridden(TexturePlatform.Android, false);
        Assert.Equal(1024u, import.MaxSizeOn(TexturePlatform.Android));
        Assert.True(import.Save());
        Assert.True(AssetDatabase.Open(_root).PlatformsOf("textures/checker.png").SaysNothing);
    }
}
