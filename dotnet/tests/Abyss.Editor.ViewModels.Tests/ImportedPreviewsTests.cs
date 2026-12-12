using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's kits: a <c>.kit</c> is made into a sheet, red on its left and blue on its right, with its
/// mipmaps; a tone; a quad; a red material; a flash material running a sprite's shader; and a clip.
/// </summary>
[Imports(".kit", Title = "Kits")]
public sealed class KitImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        byte[] pixels = new byte[8 * 4 * 4];
        for (int at = 0; at < 8 * 4; at++)
        {
            bool left = at % 8 < 4;
            pixels[at * 4] = left ? (byte)255 : (byte)0;
            pixels[(at * 4) + 2] = left ? (byte)0 : (byte)255;
            pixels[(at * 4) + 3] = 255;
        }

        context.AddImage("Sheet", new ImportedImage(8, 4, pixels) { Mipmaps = ImportMipmaps.On });
        context.AddSound("Tone", new ImportedSound(8000, 2, BleepImporter.Tone(440f, 2)));
        Vector3[] quad = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)];
        context.AddMesh("Panel", new ImportedMeshData(quad, [0, 1, 2, 0, 2, 3]));
        var red = new ImportedMaterial();
        red.Set(Shaders.Standard.Color, new Vector4(1f, 0f, 0f, 1f));
        context.AddMaterial("Red", red);
        context.AddMaterial("Flash", new ImportedMaterial(new ShaderAddress("flash.wesl")));
        var clip = new AnimationClipDocument { Samples = 8 };
        clip.Frames.Add(context.Frame(0f, "Sheet"));
        context.AddClip("Blink", clip);
    }
}

/// <summary>
/// What an importer made, previewed at its file's Inspector's foot as a file of its kind is: what is
/// picked out in the Project panel, or what it made first; an image's picture, a mipmap and a channel
/// at a time; a sound's waveform, played; a mesh and a material drawn in the engine's preview, a
/// material running a sprite's shader on a sprite; and nothing for a clip, which a clip file has none of.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedPreviewsTests : IDisposable
{
    private const string Kit = "props/tools.kit";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-previews-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedPreviewsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "props"));
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Path.Combine(Assets, "props", "tools.kit"), "a kit\n");
        File.WriteAllText(Path.Combine(_game, "shaders", "flash.wesl"), ShaderTemplates.Sprite);
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        AssetShelf.ImportedExtensions = new HashSet<string>();
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    [Fact]
    public void WhatAnImporterMadeIsPreviewedAsAFileOfItsKindIs()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<KitImporter>();
        var editor = new EditorViewModel(new Immediately(world)) { Preferences = new EditorPreferences(Path.Combine(_game, "editor.json")) };
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        editor.Refresh();
        editor.Show();
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Kit));

        // The file picked previews what it made first, the sheet; each part picked previews itself,
        // and a clip nothing.
        ImportedFileViewModel file = Picked(editor, null);
        Assert.Equal(("Sheet", ImportedKind.Image), file.Previewed);
        Assert.Equal(("Tone", ImportedKind.Sound), Picked(editor, "Tone").Previewed);
        Assert.Equal(("Panel", ImportedKind.Mesh), Picked(editor, "Panel").Previewed);
        Assert.Equal(("Red", ImportedKind.Material), Picked(editor, "Red").Previewed);
        Assert.Null(Picked(editor, "Blink").Previewed);

        // The sheet as the GPU is given it, made as large as the preview: red on its left and blue on
        // its right, a mipmap at a time, a channel at a time, and said in words.
        ImportedImagePreview sheet = Assert.IsType<ImportedImagePreview>(file.ImagePreviewOf("Sheet"));
        Assert.Same(sheet, file.ImagePreviewOf("Sheet"));
        TexturePreview whole = Assert.IsType<TexturePreview>(sheet.Picture);
        Assert.Equal((ImportViewModel.PreviewSize, ImportViewModel.PreviewSize / 2), (whole.Width, whole.Height));
        Assert.Equal([255, 0, 0, 255], whole.Pixels[..4]);
        Assert.Equal([0, 0, 255, 255], whole.Pixels[(((int)whole.Width - 1) * 4)..((int)whole.Width * 4)]);
        Assert.Equal(4U, sheet.Levels);
        Assert.Contains("8 × 4 from 8 × 4", sheet.Info, StringComparison.Ordinal);
        Assert.Contains("4 mipmaps", sheet.Info, StringComparison.Ordinal);

        int version = sheet.Version;
        sheet.Level = 1;
        Assert.NotEqual(version, sheet.Version);
        Assert.EndsWith("showing mip 1: 4 × 2", sheet.Info, StringComparison.Ordinal);
        sheet.Channel = PreviewChannel.Blue;
        Assert.Equal([0, 0, 0, 255], sheet.Picture!.Pixels[..4]);

        // Imported again, made again from the new import, its mipmap and channel kept.
        editor.Files.Reimport(Kit);
        editor.Files.Finish(() => { });
        ImportedImagePreview again = Assert.IsType<ImportedImagePreview>(file.ImagePreviewOf("Sheet"));
        Assert.NotSame(sheet, again);
        Assert.Equal((1U, PreviewChannel.Blue), (again.Level, again.Channel));

        // The tone's waveform, two channels of it, from the file the world plays, and played.
        SoundPreview sound = editor.Sounds;
        sound.Follow(file.PathOf("Tone"), Assert.IsType<string>(file.SoundFileOf("Tone")), file.Version);
        sound.Finish();
        sound.Follow(file.PathOf("Tone"), file.SoundFileOf("Tone")!, file.Version);
        Assert.Equal(2U, Assert.IsType<AudioPeaks>(sound.Peaks).Shape.Channels);
        Assert.Equal(0.25, sound.Length, 3);
        sound.Play();
        Assert.Null(sound.Problem);
        Assert.True(sound.Playing);
        sound.Follow(null);

        // The quad drawn in the engine's preview with the engine's own material, no shape to pick.
        MaterialPreview preview = editor.MaterialPreview;
        preview.FollowMesh(file.PathOf("Panel"), file.Version);
        Assert.True(preview.ShowsMesh);
        Assert.Equal(Kit + "#Panel", preview.Shown);
        Assert.Equal(Kit + "#Panel", world.PathOf(Assert.NotNull(world.MeshOf(preview.Instance)).Mesh));

        // The red material on the shape picked; the flash on a sprite, as its shader draws on nothing else.
        preview.FollowImported(file.PathOf("Red"), file.ShaderOf("Red"), file.Version);
        Assert.False(preview.ShowsMesh || preview.ShowsFlat);
        Assert.Equal(Kit + "#Red", world.PathOf(Assert.NotNull(world.MaterialOf(preview.Instance))));
        Assert.Equal(world.MeshByName("Sphere"), world.MeshOf(preview.Instance)?.Mesh);

        preview.FollowImported(file.PathOf("Flash"), file.ShaderOf("Flash"), file.Version);
        Assert.True(preview.ShowsFlat);
        Assert.Contains(SpriteEditor.Component, world.ComponentsOf(preview.Instance).Select(world.NameOf));
        preview.Follow(null);
        Assert.Null(preview.Shown);
    }

    /// <summary>The Inspector of the kit, <paramref name="label"/> picked in the Project panel under it, or the kit itself for null.</summary>
    private static ImportedFileViewModel Picked(EditorViewModel editor, string? label)
    {
        ProjectViewModel project = editor.Project;
        AssetEntryViewModel entry = project.Entries.Single(each => each.AssetPath == Kit);
        project.OpenFolder(project.FolderAt(entry.Path[..entry.Path.LastIndexOf('/')])!);
        project.Picked = label is null ? entry : project.ImportedOf(entry).Single(part => part.Name == label);
        editor.Show();
        return Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
