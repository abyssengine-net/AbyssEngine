using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A test's toolboxes: a <c>.toolbox</c> is made into a sheet, a tone, a quad, a red material and a clip.</summary>
[Imports(".toolbox", Title = "Toolboxes")]
public sealed class ToolboxImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        context.AddImage("Sheet", new ImportedImage(2, 1, [255, 0, 0, 255, 0, 0, 255, 255]));
        context.AddSound("Tone", new ImportedSound(8000, 1, [.. Enumerable.Range(0, 2000).Select(at => 0.5f * MathF.Sin(at * 0.3f))]));
        Vector3[] quad = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)];
        context.AddMesh("Panel", new ImportedMeshData(quad, [0, 1, 2, 0, 2, 3]));
        var red = new ImportedMaterial();
        red.Set(Shaders.Standard.Color, new Vector4(1f, 0f, 0f, 1f));
        context.AddMaterial("Red", red);
        var clip = new AnimationClipDocument { Samples = 8 };
        clip.Frames.Add(context.Frame(0f, "Sheet"));
        context.AddClip("Blink", clip);
    }
}

/// <summary>What an importer made, previewed at its file's Inspector's foot as a file of its kind is.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A file an importer read, picked, has the preview of what it made first at its Inspector's foot,
    /// under its rows: its sheet's picture, a channel at a time. Each part picked under it has its own:
    /// a tone's waveform with Play, a quad turned round with no shapes to pick, a material on the shape
    /// picked; and a clip, which a clip file has no preview of, none, letting go of the one before.
    /// </summary>
    [Fact]
    public void WhatAnImporterMadeIsPreviewedAtTheInspectorsFoot()
    {
        const string Toolbox = "props/tools.toolbox";
        using var folder = new Folders("props/");
        File.WriteAllText(Path.Combine(folder.Root, "props", "tools.toolbox"), "a toolbox\n");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using var schedule = new Schedule(world);
        try
        {
            schedule.ImportFiles<ToolboxImporter>();
            using GuiRuntime gui = Start(world);
            var editor = new EditorViewModel(new Immediately(world)) { Preferences = new EditorPreferences(Path.Combine(folder.Home, "editor.json")) };
            editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
            world.SceneLoader.Database = editor.Project.Database;
            editor.Refresh();
            var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
            editor.Files.Importers = world.Importers();
            editor.Files.Finish(() => { });
            editor.Project.OpenFolder(editor.Project.FolderAt("assets/props")!);
            editor.Show();
            Settle(gui, panels);

            ClickOn(gui, panels, "assets/" + Toolbox);
            Settle(gui, panels);
            Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
            (Vector2 Min, Vector2 Max) picture = Assert.NotNull(panels.PlaceOfMaterialItem("preview"));
            Assert.True(Assert.NotNull(panels.PlaceOfMaterialItem("settings")).Max.Y < picture.Min.Y, "its rows over its preview");
            Assert.NotNull(panels.PlaceOfMaterialItem("preview:RGB"));
            Assert.NotNull(panels.PlaceOfMaterialItem("preview-info"));

            // The sheet's row: its three lines inside its picture's height, which its highlight is.
            (Vector2 Min, Vector2 Max) sheet = Assert.NotNull(panels.PlaceOfMaterialItem("made-picture:Sheet"));
            (Vector2 Min, Vector2 Max) lines = Assert.NotNull(panels.PlaceOfMaterialItem("made-text:Sheet"));
            Assert.True(lines.Min.Y >= sheet.Min.Y && lines.Max.Y <= sheet.Max.Y, $"its lines {lines.Min.Y}-{lines.Max.Y} inside its picture {sheet.Min.Y}-{sheet.Max.Y}");

            AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.AssetPath == Toolbox);
            void Pick(string label)
            {
                editor.Project.Picked = editor.Project.ImportedOf(entry).Single(part => part.Name == label);
                editor.Show();
                Settle(gui, panels);
            }

            Pick("Tone");
            Assert.NotNull(panels.PlaceOfMaterialItem("sound-wave"));
            Assert.NotNull(panels.PlaceOfMaterialItem("sound-play"));
            Assert.Equal(Toolbox + "#Tone", editor.Sounds.Shown);
            Assert.Null(panels.PlaceOfMaterialItem("preview"));

            Pick("Panel");
            Assert.NotNull(panels.PlaceOfMaterialItem("preview-pane"));
            Assert.Null(panels.PlaceOfMaterialItem("preview-shape:Sphere"));
            Assert.NotNull(panels.PlaceOfMaterialItem("preview-light"));
            Assert.Equal(Toolbox + "#Panel", editor.MaterialPreview.Shown);
            Assert.True(editor.MaterialPreview.ShowsMesh);
            Assert.Null(editor.Sounds.Shown);

            Pick("Red");
            Assert.All(MaterialPreview.Shapes, shape => Assert.NotNull(panels.PlaceOfMaterialItem($"preview-shape:{shape}")));
            Assert.Equal(Toolbox + "#Red", editor.MaterialPreview.Shown);

            Pick("Blink");
            Assert.Null(panels.PlaceOfMaterialItem("preview-fold"));
            Assert.Null(editor.MaterialPreview.Shown);
        }
        finally
        {
            AssetShelf.ImportedExtensions = new HashSet<string>();
        }
    }
}
