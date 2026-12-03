using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A file's inspector, whatever the file: its settings scrolling over Apply and Revert, where they
/// wait for Apply, and its preview at the foot, folded away for every kind of file at once.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A texture's settings scroll over Apply and Revert, under which are its preview's row and its
    /// picture; folded, its row alone, named, the settings given the room. A sound picked next is folded
    /// too, so nothing of it is heard; shown, its waveform is under its row. A render texture, which
    /// saves as it is edited, has no Apply: its picture's row is under its settings.
    /// </summary>
    [Fact]
    public void EveryFilesPreviewIsAtTheInspectorsFootAndFoldsForAll()
    {
        using var folder = new Folders("files/");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(folder.Root, "files", "checker.png"));
        File.WriteAllBytes(Path.Combine(folder.Root, "files", "hum.wav"), Hum());
        File.WriteAllText(Path.Combine(folder.Root, "files", "monitor.rtex"), new RenderTextureFile().ToJson());
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/files")!);
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/files/checker.png");
        Settle(gui, panels);
        Assert.IsType<ImportViewModel>(editor.Inspector.File);
        (Vector2 Min, Vector2 Max) settings = Place("settings");
        (Vector2 Min, Vector2 Max) apply = Place("apply-row");
        (Vector2 Min, Vector2 Max) fold = Place("preview-fold");
        Assert.True(apply.Min.Y >= settings.Max.Y, "Apply is not under the settings");
        Assert.True(fold.Min.Y >= apply.Max.Y, "the preview is not under Apply");
        Assert.True(Place("preview").Min.Y >= fold.Max.Y, "the picture is not under its row");

        Assert.Null(panels.PlaceOfMaterialItem("preview-name"));
        Click(gui, panels, Center(fold));
        Settle(gui, panels);
        Assert.True(editor.PreviewFolded);
        Assert.NotNull(panels.PlaceOfMaterialItem("preview-name"));
        Assert.Null(panels.PlaceOfMaterialItem("preview"));
        Assert.True(Place("settings").Max.Y > settings.Max.Y + 100f, "the settings are not given the room");

        ClickOn(gui, panels, "assets/files/hum.wav");
        Settle(gui, panels);
        Assert.IsType<AudioClipViewModel>(editor.Inspector.File);
        Assert.True(Place("apply-row").Min.Y >= Place("settings").Max.Y, "Apply is not under the settings");
        Assert.Null(panels.PlaceOfMaterialItem("sound-wave"));
        Assert.Null(editor.Sounds.Shown);

        Click(gui, panels, Center(Place("preview-fold")));
        Settle(gui, panels);
        Assert.False(editor.PreviewFolded);
        Assert.True(Place("sound-play").Min.Y >= Place("apply-row").Max.Y, "Play is not on the preview's row");
        Assert.True(Place("sound-wave").Min.Y > Place("sound-play").Max.Y, "the waveform is not under the row");
        Assert.Equal("files/hum.wav", editor.Sounds.Shown);

        ClickOn(gui, panels, "assets/files/monitor.rtex");
        Settle(gui, panels);
        Assert.IsType<RenderTextureFileViewModel>(editor.Inspector.File);
        Assert.Null(panels.PlaceOfMaterialItem("apply-row"));
        Assert.True(Place("preview-fold").Min.Y >= Place("settings").Max.Y, "the preview is not under the settings");
        Assert.NotNull(panels.PlaceOfMaterialItem("rt-pixels"));
        Program.ShowRenderTexture(world, panels);
        Settle(gui, panels);
        Assert.True(Place("rt-preview").Min.Y >= Place("preview-fold").Max.Y, "the picture is not under its row");

        (Vector2 Min, Vector2 Max) Place(string key) => Assert.NotNull(panels.PlaceOfMaterialItem(key));
    }

    /// <summary>A WAV of a quarter of a second of a 440 Hz hum, mono, 16 bits at 8,000 Hz.</summary>
    private static byte[] Hum()
    {
        const int Rate = 8_000;
        const int Samples = Rate / 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (Samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(Samples * 2);
        for (int at = 0; at < Samples; at++)
        {
            writer.Write((short)(Math.Sin(at * 440.0 * 2 * Math.PI / Rate) * 8_000));
        }

        writer.Flush();
        return stream.ToArray();
    }
}
