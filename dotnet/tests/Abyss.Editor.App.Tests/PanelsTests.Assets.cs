using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A project file picked: a material's shader, a texture slot, a shader's variants, a sound's and a
/// text file's import, tiles and previews, images edited together, models, meshes and slots, a
/// camera's fields, and structs' numbers.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A material file picked shows its Shader list, Bevy's own surface first and then the game's
    /// shaders; a shader picked from it is a change of the file, undone by name.
    /// </summary>
    [Fact]
    public void AMaterialFilePickedPicksItsShaderFromAList()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = MaterialProject(gui, folder);

        ClickOn(gui, panels, "assets/Red.mat");
        Assert.IsType<MaterialFileViewModel>(editor.Inspector.File);
        RedRead(editor);
        Settle(gui, panels);

        Assert.Null(panels.PlaceOfMaterialItem("material-slot"));
        Assert.NotNull(panels.PlaceOfMaterialItem("base_color_texture"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("shader:Standard"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader:glow.wgsl"))));

        Assert.Equal("Undo Red.mat shader", editor.History.UndoName);
    }

    /// <summary>
    /// A material's Shader list has a shader in a folder under the folder's submenu, by its file's
    /// name as words; typed into, it finds a shader by name, Enter picking the first it finds.
    /// </summary>
    [Fact]
    public void AMaterialsShaderListFoldsShadersAndFindsThemByName()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders", "effects")).FullName, "fire_ball.wgsl"), "// fire");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = MaterialProject(gui, folder);
        List<string> written = [];
        editor.Inspector.Changed += change => written.AddRange(change is MaterialFileChange file ? [file.After] : []);

        ClickOn(gui, panels, "assets/Red.mat");
        RedRead(editor);
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("shader:glow.wgsl"));
        Assert.Null(panels.PlaceOfMaterialItem("shader:effects/fire_ball.wgsl"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader-folder:Effects"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader:effects/fire_ball.wgsl"))));
        Assert.Contains("\"shader\": \"shaders/effects/fire_ball.wgsl\"", Assert.Single(written), StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader"))));
        Type(gui, panels, "glo");
        Press(gui, panels, Key.Enter);
        Assert.Equal(2, written.Count);
        Assert.Contains("\"shader\": \"shaders/glow.wgsl\"", written[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// An image dragged from the Project panel onto a material file's texture slot is a change of
    /// the file; and one picked from the slot's list, None first, is too.
    /// </summary>
    [Fact]
    public void AnImageDroppedOnATextureSlotIsWrittenIntoTheFile()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = MaterialProject(gui, folder);

        // Its picture folded away, so its rows have the room the test's window gives them.
        editor.PreviewFolded = true;
        ClickOn(gui, panels, "assets/Red.mat");
        RedRead(editor);
        Settle(gui, panels);

        DragTo(gui, panels, Middle(panels, "assets/rock.png"), Center(Assert.NotNull(panels.PlaceOfMaterialItem("base_color_texture"))));
        Assert.IsType<MaterialFileViewModel>(editor.Inspector.File);
        Assert.Equal("Undo Red.mat base_color_texture", editor.History.UndoName);
        Assert.Equal(1, editor.History.Count);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("emissive_texture:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("emissive_texture:rock.png"))));
        Assert.Equal("Undo Red.mat emissive_texture", editor.History.UndoName);
    }

    /// <summary>
    /// A shader whose variants compile turns on its tile and says so in the status bar; picked, its
    /// inspector lists them a row each, and Clear forgets them. Use Compiled Shaders, in the Edit
    /// menu, turns drawing from compiled variants on and off.
    /// </summary>
    [Fact]
    public void AShadersVariantsCompileAndItsInspectorListsThem()
    {
        const string Plain = """
            struct Params {
                @color color: vec4<f32>,
            }

            @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

            @fragment
            fn fragment() -> @location(0) vec4<f32> {
                @if(WARM) {
                    return params.color * 2.0;
                } @else {
                    return params.color;
                }
            }
            """;

        using var folder = new Folders();
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "plain.wgsl"), Plain);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.ShadersFolder = "shaders";
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);

        editor.Variants.Drew([new DrawnVariant("plain.wgsl", "MATERIAL_BIND_GROUP=3u WARM"), new DrawnVariant("plain.wgsl", "MATERIAL_BIND_GROUP=3u")]);
        editor.Show();
        Settle(gui, panels);
        Assert.True(panels.ShowsImporting("shaders/plain.wgsl"));
        // Compiling on a thread of its own, so as far along as it got: either variant.
        Assert.Matches("^Compiling shaders [12] of 2 · plain.wgsl$", panels.StatusImporting);

        editor.Variants.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.False(panels.ShowsImporting("shaders/plain.wgsl"));
        Assert.Null(panels.StatusImporting);

        ClickOn(gui, panels, "shaders/plain.wgsl");
        ShaderViewModel shader = Assert.IsType<ShaderViewModel>(editor.Inspector.File);
        Assert.Equal("2 collected · 2 compiled", shader.Counts);
        Assert.NotNull(panels.PlaceOfMaterialItem("shader-variants"));
        Assert.NotNull(panels.PlaceOfMaterialItem("shader-rows"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("shader-clear"))));
        Assert.Empty(editor.Variants.Cache.Of("plain.wgsl"));
        Assert.Equal("0 collected · 0 compiled", shader.Counts);
        Assert.Null(panels.PlaceOfMaterialItem("shader-rows"));

        OnEdit(gui, panels, "Edit/Use Compiled Shaders");
        Assert.True(editor.Variants.UseCompiled);
        OnEdit(gui, panels, "Edit/Use Compiled Shaders");
        Assert.False(editor.Variants.UseCompiled);
    }

    /// <summary>
    /// A sound clip's tile is drawn in coral; picked, the inspector shows Force To Mono, its Load Type,
    /// its Compression Format, Sample Rate Setting and its sizes - Quality under the format only for
    /// Vorbis, and Sample Rate under the setting only while it is overridden, their values in the
    /// column the others' are - and Apply writes what is chosen into its sidecar.
    /// </summary>
    [Fact]
    public void ASoundClipPickedShowsItsLoadTypeAndApplies()
    {
        using var folder = new Folders("audio/");
        byte[] wav = [.. "RIFF"u8, 36, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 64, 31, 0, 0, 128, 62, 0, 0, 2, 0, 16, 0, .. "data"u8, 0, 0, 0, 0];
        File.WriteAllBytes(Path.Combine(folder.Root, "audio", "hit.wav"), wav);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/audio")!);
        Settle(gui, panels);

        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.Path == "assets/audio/hit.wav");
        Assert.Equal(ImGui.GetColorU32(Panels.AudioColor), Panels.IconColorOf(entry, 0u));

        ClickOn(gui, panels, "assets/audio/hit.wav");
        AudioClipViewModel clip = Assert.IsType<AudioClipViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfMaterialItem("load-type"));
        string[] rows = ["force-to-mono", "load-type", "compression-format", "sample-rate-setting", "sizes"];
        float[] tops = [.. rows.Select(row => Assert.NotNull(panels.PlaceOfMaterialItem(row)).Min.Y)];
        Assert.Equal(tops.Order(), tops);
        Assert.Null(panels.PlaceOfMaterialItem("quality"));
        Assert.Null(panels.PlaceOfMaterialItem("sample-rate"));

        clip.Compression = AudioCompression.Vorbis;
        clip.OverridesSampleRate = true;
        Settle(gui, panels);
        (Vector2 Min, Vector2 Max) format = panels.PlaceOfMaterialItem("compression-format")!.Value;
        (Vector2 Min, Vector2 Max) quality = Assert.NotNull(panels.PlaceOfMaterialItem("quality"));
        (Vector2 Min, Vector2 Max) setting = panels.PlaceOfMaterialItem("sample-rate-setting")!.Value;
        (Vector2 Min, Vector2 Max) rate = Assert.NotNull(panels.PlaceOfMaterialItem("sample-rate"));
        Assert.True(quality.Min.Y >= format.Max.Y && quality.Max.Y <= setting.Min.Y, "Quality is not between the format and the rate setting");
        Assert.True(rate.Min.Y >= setting.Max.Y && rate.Max.Y <= panels.PlaceOfMaterialItem("sizes")!.Value.Min.Y, "Sample Rate is not under its setting");
        Assert.Equal(format.Min.X, quality.Min.X, 1f);
        Assert.Equal(setting.Min.X, rate.Min.X, 1f);

        // ADPCM and PCM have no quality.
        foreach (AudioCompression compression in new[] { AudioCompression.Adpcm, AudioCompression.Pcm })
        {
            clip.Compression = compression;
            Settle(gui, panels);
            Assert.Null(panels.PlaceOfMaterialItem("quality"));
        }

        clip.Revert.Execute();
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfMaterialItem("quality"));
        Assert.Null(panels.PlaceOfMaterialItem("sample-rate"));

        clip.LoadType = AudioLoadType.Streaming;
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("apply"))));
        Assert.False(clip.Changed);
        Assert.Equal(AudioLoadType.Streaming, AssetDatabase.Open(folder.Root).AudioOf("audio/hit.wav").LoadType);
    }

    /// <summary>
    /// A text file's tile is drawn in file-text; picked, the inspector shows Import As, and License
    /// shows Covers, License and URL under it, their values in its column; Apply writes the license
    /// into its sidecar.
    /// </summary>
    [Fact]
    public void ATextFilePickedShowsItsImportAndApplies()
    {
        using var folder = new Folders("fonts/Bytesized/");
        File.WriteAllText(Path.Combine(folder.Root, "fonts", "Bytesized", "OFL.txt"), "Copyright 2026 The Bytesized Authors");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/fonts/Bytesized")!);
        Settle(gui, panels);
        Assert.Equal(Icons.FileTxt, Panels.IconOf(AssetFlavor.Text));
        Assert.Equal(Icons.FileMd, Panels.TextIconOf("assets/README.md"));
        Assert.Equal(Icons.FileTxt, Panels.TextIconOf("assets/fonts/Bytesized/OFL.txt"));

        ClickOn(gui, panels, "assets/fonts/Bytesized/OFL.txt");
        TextFileViewModel file = Assert.IsType<TextFileViewModel>(editor.Inspector.File);
        (Vector2 Min, Vector2 Max) import = Assert.NotNull(panels.PlaceOfMaterialItem("import-as"));
        Assert.Null(panels.PlaceOfMaterialItem("covers"));

        file.ImportAs = TextImportAs.License;
        Settle(gui, panels);
        string[] rows = ["import-as", "covers", "license", "url", "text:apply"];
        float[] tops = [.. rows.Select(row => Assert.NotNull(panels.PlaceOfMaterialItem(row)).Min.Y)];
        Assert.Equal(tops.Order(), tops);
        Assert.Equal(import.Min.X, panels.PlaceOfMaterialItem("license")!.Value.Min.X, 1f);

        file.License = "OFL-1.1";
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("text:apply"))));
        Assert.False(file.Changed);
        Assert.Equal(new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", string.Empty), AssetDatabase.Open(folder.Root).TextImportOf("fonts/Bytesized/OFL.txt"));
    }

    /// <summary>
    /// Every kind of file's tile icon is one of the editor's icons, so none is drawn as the box of a
    /// character missing; a sound clip's is file-audio.
    /// </summary>
    [Fact]
    public void EveryKindOfFilesTileIconIsAnIcon()
    {
        foreach (AssetFlavor flavor in Enum.GetValues<AssetFlavor>())
        {
            Assert.Contains(Panels.IconOf(flavor), Icons.All);
        }

        Assert.Equal(Icons.FileAudio, Panels.IconOf(AssetFlavor.Audio));
    }

    /// <summary>
    /// An image's tile in the Project panel is a picture of it once it is read, uploaded as a paint
    /// texture of the panel's pictures, crisp for an image no larger than its tile. Where it is drawn
    /// smaller than its pixels - on a smaller tile, or a line of the list - it is drawn from a copy
    /// that small, smooth, in a texture of its own, so none of its pixels' rows is left out; each is
    /// kept, and uploaded again by none.
    /// </summary>
    [Fact]
    public void AnImagesTileIsAPictureOfIt()
    {
        using var folder = new Folders("sprites/");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(folder.Root, "sprites", "checker.png"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        List<(uint Texture, uint Width, uint Height, bool Nearest)> uploads = [];
        var panels = new Panels(editor)
        {
            UploadTexture = (texture, width, height, pixels) =>
            {
                uploads.Add((texture, width, height, false));
                world.SetPaintTexture(texture, width, height, pixels);
            },
            UploadNearestTexture = (texture, width, height, pixels) =>
            {
                uploads.Add((texture, width, height, true));
                world.SetPaintTexture(texture, width, height, pixels, nearest: true);
            },
        };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        editor.Project.IconSize = 50;
        Assert.Equal(64f, editor.Project.IconPixels);
        Settle(gui, panels);
        editor.Project.Thumbnails.Finish();
        Settle(gui, panels);

        Assert.Equal([(Panels.ThumbnailTextures, 64u, 64u, true)], uploads);

        editor.Project.IconSize = ProjectViewModel.DefaultIconSize;
        Settle(gui, panels);
        Assert.Equal((Panels.ThumbnailTextures + 1, 48u, 48u, false), uploads[^1]);
        uploads.Clear();

        editor.Project.IconSize = 0;
        Settle(gui, panels);
        Assert.True(editor.Project.IsList);
        (uint texture, uint width, uint height, bool nearest) = Assert.Single(uploads);
        Assert.Equal((Panels.ThumbnailTextures + 2, false), (texture, nearest));
        Assert.True(width < 48 && width == height, $"a {width} by {height} copy, as small as the line");

        editor.Project.IconSize = 50;
        Settle(gui, panels);
        Assert.Single(uploads);
    }

    /// <summary>
    /// Two images picked in the Project panel are one inspector of their import settings, edited
    /// together: no preview of one, and once both are sprites, their Sprite Mode and Pixels Per Unit;
    /// Apply writes each.
    /// </summary>
    [Fact]
    public void TwoImagesPickedAreEditedTogether()
    {
        using var folder = new Folders("sprites/");
        foreach (string name in new[] { "knight.png", "bandit.png" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(folder.Root, "sprites", name));
        }

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        var database = AssetDatabase.Open(folder.Root);
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        ProjectItemViewModel Item(string path) => Assert.Single(editor.Project.Contents, item => item.Path == path);
        editor.Project.Click(Item("assets/sprites/knight.png"), false, false);
        editor.Project.Click(Item("assets/sprites/bandit.png"), toggle: true);
        Settle(gui, panels);

        ImportsViewModel images = Assert.IsType<ImportsViewModel>(editor.Inspector.File);
        Assert.Equal("2 texture importers", editor.Inspector.Header);
        Assert.NotNull(panels.PlaceOfMaterialItem("texture-type"));
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("preview"));
        Assert.Null(panels.PlaceOfMaterialItem("sprite-mode"));

        images.TextureType = ImportTextureType.Sprite;
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("sprite-mode"));
        Assert.NotNull(panels.PlaceOfMaterialItem("pixels-per-unit"));
        Assert.Null(panels.PlaceOfMaterialItem("sprite-editor"));

        images.Apply.Execute();
        Assert.All(new[] { "sprites/knight.png", "sprites/bandit.png" }, path => Assert.Equal(ImportTextureType.Sprite, database.SettingsOf(path).TextureType));
    }

    /// <summary>
    /// A texture importing turns on its tile and says so in the status bar; once it lands, picked,
    /// the inspector shows its import's preview, uploaded as a paint texture of its own, and a
    /// channel's button uploads that channel's picture at once.
    /// </summary>
    [Fact]
    public void ATextureImportingTurnsAndPickedShowsItsPreview()
    {
        using var folder = new Folders("textures/");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(folder.Root, "textures", "checker.png"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        List<(uint Texture, uint Width, uint Height)> uploads = [];
        byte[] uploaded = [];
        var panels = new Panels(editor)
        {
            UploadTexture = (texture, width, height, pixels) =>
            {
                uploads.Add((texture, width, height));

                // The preview's own: the tile's thumbnail of the same image is made on another
                // thread, and can land after it.
                if (texture == Panels.PreviewTexture)
                {
                    uploaded = pixels;
                }

                world.SetPaintTexture(texture, width, height, pixels);
            },
        };
        int Previews() => uploads.Count(upload => upload.Texture == Panels.PreviewTexture);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/textures")!);
        Settle(gui, panels);

        Assert.True(panels.ShowsImporting("assets/textures/checker.png"));
        Assert.Equal("Importing 1 of 1 · checker.png", panels.StatusImporting);

        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.False(panels.ShowsImporting("assets/textures/checker.png"));
        Assert.Null(panels.StatusImporting);

        ClickOn(gui, panels, "assets/textures/checker.png");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.Contains((Panels.PreviewTexture, 256u, 256u), uploads);
        Assert.NotNull(panels.PlaceOfMaterialItem("preview"));
        (Vector2 Min, Vector2 Max) mip = Assert.NotNull(panels.PlaceOfMaterialItem("preview:mip"));
        (Vector2 Min, Vector2 Max) rgb = Assert.NotNull(panels.PlaceOfMaterialItem("preview:RGB"));
        Assert.Equal(rgb.Min.Y, mip.Min.Y, 1f);
        Assert.True(mip.Min.X > rgb.Max.X, "the mipmap's slider is not after the channels on their row");
        Assert.Null(panels.PlaceOfMaterialItem("preview-name"));
        Assert.NotNull(panels.PlaceOfMaterialItem("texture-type"));
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));

        // A small mipmap is uploaded texel by texel, each a square of pixels, the whole preview's size.
        int before = Previews();
        import.PreviewLevel = 6;
        Settle(gui, panels);
        Assert.Equal(before + 1, Previews());
        Assert.Equal((Panels.PreviewTexture, 256u, 256u), uploads.Last(upload => upload.Texture == Panels.PreviewTexture));
        import.PreviewLevel = 0;
        Settle(gui, panels);

        // A channel's button uploads that channel's picture, not the one shown when it was clicked.
        byte[] color = uploaded;
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview:A"))));
        Assert.Equal(PreviewChannel.Alpha, import.PreviewChannel);
        Assert.Equal(import.Preview?.Pixels, uploaded);
        Assert.NotEqual(color, uploaded);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview:RGB"))));
        Assert.Equal(PreviewChannel.Rgb, import.PreviewChannel);
        Assert.Equal(color, uploaded);
    }

    /// <summary>
    /// A texture's Size and Compression has a tab for its Default and each platform: a platform's
    /// clicked shows its switch in place of the Default's rows, and its Format on Android and iOS; the
    /// switch clicked overrides the Default there alone; the tab shown imports it for a phone, and
    /// says what that made; and the Default's tab clicked shows the Default's rows again.
    /// </summary>
    [Fact]
    public void ATexturesPlatformTabsOverrideItsSizeAndCompression()
    {
        using var folder = new Folders("textures/");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(folder.Root, "textures", "checker.png"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        // Its picture folded away, so its rows have the room the test's window gives them.
        editor.PreviewFolded = true;
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/textures")!);
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/textures/checker.png");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("override:Android"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("texture-tab:Android"))));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfMaterialItem("compression"));
        Assert.NotNull(panels.PlaceOfMaterialItem("compression:Android"));
        Assert.NotNull(panels.PlaceOfMaterialItem("format:Android"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("override:Android"))));
        Settle(gui, panels);
        Assert.True(import.Overridden(TexturePlatform.Android));
        Assert.True(import.Changed);

        // Shown, the tab imported it for a phone.
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.StartsWith("ASTC 6x6 sRGB · 66 × 66", import.FormatShownOn(TexturePlatform.Android), StringComparison.Ordinal);
        Assert.Contains("ASTC 6x6 sRGB", import.PreviewInfo, StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("texture-tab:iOS"))));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("format:iOS"));
        Assert.False(import.Overridden(TexturePlatform.IOS), "Android's override is Android's alone");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("texture-tab:Web"))));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("override:Web"));
        Assert.Null(panels.PlaceOfMaterialItem("format:Web"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("texture-tab:Default"))));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("override:Web"));
        Assert.DoesNotContain("ASTC", import.PreviewInfo, StringComparison.Ordinal);
    }

    /// <summary>
    /// A texture set to Cubemap shows what a cubemap has: its Max Face Size, and the layout its shape is
    /// read as beside its format; and none of the compression or the platform tabs it never uses.
    /// </summary>
    [Fact]
    public void ACubemapsImportSettingsAreItsOwn()
    {
        using var folder = new Folders("textures/");
        File.WriteAllBytes(Path.Combine(folder.Root, "textures", "sky.tga"), Tga(128, 64));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/textures")!);
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/textures/sky.tga");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("max-face-size"));

        import.TextureType = ImportTextureType.Cubemap;
        Assert.True(import.Save());
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfMaterialItem("max-face-size"));
        Assert.NotNull(panels.PlaceOfMaterialItem("cubemap-layout"));
        Assert.Null(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("texture-tab:Android"));
        Assert.Equal("Panorama, 128 × 64", import.CubemapLayout);
        Assert.StartsWith("RGB9E5 HDR · six faces of 32 × 32", import.Format, StringComparison.Ordinal);
    }

    /// <summary>
    /// A texture set to 3D shows what a 3D texture has: its Columns and Rows, its format three sizes
    /// deep, and a preview of all of it, a cube a drag across turns, or of a slice of it; and none of
    /// the mipmaps, Max Size, compression or platform tabs it never uses.
    /// </summary>
    [Fact]
    public void A3DTexturesImportSettingsAreItsOwn()
    {
        using var folder = new Folders("textures/");
        File.WriteAllBytes(Path.Combine(folder.Root, "textures", "smoke.tga"), Tga(64, 32));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/textures")!);
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/textures/smoke.tga");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfMaterialItem("texture-shape"));
        Assert.NotNull(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("slices:Columns"));

        import.Shape = ImportShape.Volume;
        (import.Columns, import.Rows) = (4, 2);
        Assert.True(import.Save());
        editor.Textures.Finish();
        editor.Show();
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfMaterialItem("slices:Columns"));
        Assert.NotNull(panels.PlaceOfMaterialItem("slices:Rows"));
        Assert.NotNull(panels.PlaceOfMaterialItem("volume-format"));
        Assert.NotNull(panels.PlaceOfMaterialItem("preview:Volume"));
        Assert.Null(panels.PlaceOfMaterialItem("preview:slice"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview:Slice"))));
        Settle(gui, panels);
        Assert.True(import.PreviewsSlices);
        Assert.NotNull(panels.PlaceOfMaterialItem("preview:slice"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview:Volume"))));
        Settle(gui, panels);
        Assert.False(import.PreviewsSlices);
        float yaw = import.PreviewYaw;
        Vector2 middle = Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview")));
        DragTo(gui, panels, middle, middle + new Vector2(40f, 0f));
        Assert.True(import.PreviewYaw < yaw, $"turned with the pointer, to the right: {yaw} to {import.PreviewYaw}");
        Assert.Null(panels.PlaceOfMaterialItem("compression"));
        Assert.Null(panels.PlaceOfMaterialItem("preview:mip"));
        Assert.Null(panels.PlaceOfMaterialItem("texture-tab:Android"));
        Assert.StartsWith("RGBA8 sRGB · 16 × 16 × 8", import.Format, StringComparison.Ordinal);
    }

    /// <summary>An uncompressed TGA <paramref name="width"/> by <paramref name="height"/>, sky blue, its first row at the top.</summary>
    private static byte[] Tga(int width, int height)
    {
        byte[] tga = new byte[18 + (width * height * 4)];
        tga[2] = 2;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(12), (ushort)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(14), (ushort)height);
        tga[16] = 32;
        tga[17] = 0x28;
        for (int at = 18; at < tga.Length; at += 4)
        {
            (tga[at], tga[at + 1], tga[at + 2], tga[at + 3]) = (220, 140, 90, 255);
        }

        return tga;
    }

    /// <summary>
    /// A sound clip importing turns on its tile and says so in the status bar, and its inspector
    /// says it is importing; once it lands, its sizes say what the import made.
    /// </summary>
    [Fact]
    public void ASoundClipImportingTurnsAndSaysItsSizes()
    {
        using var folder = new Folders("audio/");
        const int Rate = 8_000;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + (Rate * 2));
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(Rate);
            writer.Write(Rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(Rate * 2);
            for (int at = 0; at < Rate; at++)
            {
                writer.Write((short)(Math.Sin(at * 440.0 * 2 * Math.PI / Rate) * 8_000));
            }

            writer.Flush();
            File.WriteAllBytes(Path.Combine(folder.Root, "audio", "step.wav"), stream.ToArray());
        }

        AssetDatabase database = AssetDatabase.Open(folder.Root);
        Assert.True(database.SetAudio("audio/step.wav", new AudioImport(AudioLoadType.DecompressOnLoad, AudioEncoding.Default with { Compression = AudioCompression.Pcm })));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/audio")!);
        Settle(gui, panels);

        Assert.True(panels.ShowsImporting("assets/audio/step.wav"));
        Assert.Equal("Importing 1 of 1 · step.wav", panels.StatusImporting);
        ClickOn(gui, panels, "assets/audio/step.wav");
        AudioClipViewModel clip = Assert.IsType<AudioClipViewModel>(editor.Inspector.File);
        Assert.True(clip.Importing);
        Assert.Equal("Original 15.7 KB, importing", clip.Sizes);

        editor.Clips.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.False(panels.ShowsImporting("assets/audio/step.wav"));
        Assert.Null(panels.StatusImporting);
        Assert.Equal("Original 15.7 KB, Imported 15.7 KB (100.0%)", clip.Sizes);
    }

    /// <summary>
    /// A sound clip picked is heard in its inspector: what its file holds, Play and Loop and the time
    /// in a row, and its waveform as wide as the inspector, a row a channel; Play turns to Stop, Loop
    /// lights, a click on the waveform plays from there and draws the playhead there; and another file
    /// picked stops it.
    /// </summary>
    [Fact]
    public void ASoundClipPickedIsHeardInItsInspector()
    {
        using var folder = new Folders("audio/");
        const int Rate = 8_000;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + (Rate * 4));
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write(Rate);
            writer.Write(Rate * 4);
            writer.Write((short)4);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(Rate * 4);
            for (int at = 0; at < Rate; at++)
            {
                writer.Write((short)(Math.Sin(at * 440.0 * 2 * Math.PI / Rate) * 8_000));
                writer.Write((short)(Math.Sin(at * 660.0 * 2 * Math.PI / Rate) * 8_000));
            }

            writer.Flush();
            File.WriteAllBytes(Path.Combine(folder.Root, "audio", "duet.wav"), stream.ToArray());
            File.WriteAllBytes(Path.Combine(folder.Root, "audio", "other.wav"), stream.ToArray());
            File.WriteAllText(Path.Combine(folder.Root, "audio", "readme.txt"), "the sounds");
        }

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/audio")!);
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/audio/duet.wav");
        editor.Sounds.Finish();
        Settle(gui, panels);
        Assert.Equal("PCM · 8,000 Hz · Stereo · 0:01.000 · 31.3 KB", editor.Sounds.Info);
        foreach (string row in new[] { "sound-info", "sound-play", "sound-loop", "sound-time", "sound-wave" })
        {
            Assert.NotNull(panels.PlaceOfMaterialItem(row));
        }

        (Vector2 Min, Vector2 Max) wave = panels.PlaceOfMaterialItem("sound-wave")!.Value;
        (Vector2 Min, Vector2 Max) time = panels.PlaceOfMaterialItem("sound-time")!.Value;
        Assert.Equal((2, (int)(wave.Max.X - wave.Min.X)), panels.WaveDrawn);
        Assert.True(time.Max.X >= wave.Max.X - 2f, "the time is not at the row's right end");
        Assert.True(wave.Min.Y >= panels.PlaceOfMaterialItem("sound-play")!.Value.Max.Y, "the waveform is not under the row");
        Assert.Equal(Icons.Play, panels.IconButtons["sound-play"].Icon);

        Click(gui, panels, Center(panels.PlaceOfMaterialItem("sound-loop")!.Value));
        Assert.True(editor.Sounds.Loop);
        Click(gui, panels, Center(panels.PlaceOfMaterialItem("sound-play")!.Value));
        Assert.True(editor.Sounds.Playing);
        Settle(gui, panels);
        Assert.Equal(Icons.Stop, panels.IconButtons["sound-play"].Icon);
        Click(gui, panels, Center(panels.PlaceOfMaterialItem("sound-play")!.Value));
        Assert.False(editor.Sounds.Playing);

        // A click three quarters across plays from three quarters in, the playhead drawn there.
        float width = wave.Max.X - wave.Min.X;
        Click(gui, panels, new Vector2(wave.Min.X + (width * 0.75f), (wave.Min.Y + wave.Max.Y) / 2f));
        Assert.True(editor.Sounds.Playing);
        Assert.InRange(editor.Sounds.Position, 0.7, 0.8);
        Assert.InRange(panels.Playhead, width * 0.7f, width * 0.85f);

        ClickOn(gui, panels, "assets/audio/other.wav");
        Assert.False(editor.Sounds.Playing);
        Assert.Equal("audio/other.wav", editor.Sounds.Shown);

        // A file that is no clip picked: nothing is heard.
        Click(gui, panels, Center(panels.PlaceOfMaterialItem("sound-play")!.Value));
        Assert.True(editor.Sounds.Playing);
        ClickOn(gui, panels, "assets/audio/readme.txt");
        Settle(gui, panels);
        Assert.False(editor.Sounds.Playing);
        Assert.Null(editor.Sounds.Shown);
    }

    /// <summary>
    /// A model importing turns on its tile and says so in the status bar; once it lands, picked,
    /// the inspector shows its settings in its Scene and Geometry sections and a row for its
    /// mesh, the smoothing angle grayed until normals are calculated, then dragged.
    /// </summary>
    [Fact]
    public void AModelImportingTurnsAndPickedListsItsMeshes()
    {
        using var folder = new Folders("models/");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(folder.Root, "models", "pyramid.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        Settle(gui, panels);

        Assert.True(panels.ShowsImporting("assets/models/pyramid.gltf"));
        Assert.Equal("Importing 1 of 1 · pyramid.gltf", panels.StatusImporting);

        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);
        Assert.False(panels.ShowsImporting("assets/models/pyramid.gltf"));
        Assert.Null(panels.StatusImporting);

        ClickOn(gui, panels, "assets/models/pyramid.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("scale-factor"));
        Assert.NotNull(panels.PlaceOfMaterialItem("normals"));
        Assert.NotNull(panels.PlaceOfMaterialItem("mesh:Meshes/Pyramid"));

        // Grayed while normals are imported: a click on it changes nothing.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("smoothing-angle"))));
        Assert.Equal(60, import.SmoothingAngle);
        Assert.False(import.Changed);

        import.Normals = ImportNormals.Calculate;
        Settle(gui, panels);
        Click(gui, panels, Center(Reveal(gui, panels, "smoothing-angle")));
        Assert.InRange(import.SmoothingAngle, 80, 100);
        Assert.True(import.Changed);

        // The prefab's, in the Scene section: a switch.
        Assert.False(import.PreserveHierarchy);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preserve-hierarchy"))));
        Assert.True(import.PreserveHierarchy);
    }

    /// <summary>
    /// A material file's slot naming an image the project does not have says it is missing, its icon
    /// in the warning's color, where one naming an image it has shows its name; the image put in the
    /// project, the slot shows it.
    /// </summary>
    [Fact]
    public void ASlotNamingAnImageTheProjectHasNotSaysItIsMissing()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(
            Path.Combine(folder.Root, "Face.mat"),
            """{ "abyssMaterial": 1, "textures": { "base_color": "faces/Dino_Face01.png", "emissive": "rock.png" } }""");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Saver.Root = folder.Root;
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/Face.mat");
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        Assert.IsType<MaterialFileViewModel>(editor.Inspector.File);

        int Warned(string slot)
        {
            (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfMaterialItem(slot));
            uint warning = ImGui.ColorConvertFloat4ToU32(Panels.WarningColor);
            ImDrawDataPtr data = ImGui.GetDrawData();
            int count = 0;
            for (int list = 0; list < data.CmdLists.Size; list++)
            {
                ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
                for (int at = 0; at < vertices.Size; at++)
                {
                    Vector2 point = vertices[at].pos;
                    count += vertices[at].col == warning && point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y ? 1 : 0;
                }
            }

            return count;
        }

        ScrolledTo(gui, panels, "emissive_texture");
        Assert.True(Warned("base_color_texture") > 0, "the missing image's slot");
        Assert.Equal(0, Warned("emissive_texture"));

        Directory.CreateDirectory(Path.Combine(folder.Root, "faces"));
        File.Copy(Path.Combine(folder.Root, "rock.png"), Path.Combine(folder.Root, "faces", "Dino_Face01.png"));
        editor.Project.Database.Refresh();
        Settle(gui, panels);
        Assert.Equal(0, Warned("base_color_texture"));
    }

    /// <summary>
    /// Where a material's item is once the Inspector is scrolled down to it with the wheel, a line at a time, as a
    /// person reaches a row under the fold: drawn whole, above the preview at the Inspector's foot, which stays in
    /// sight as the rows scroll.
    /// </summary>
    private static (Vector2 Min, Vector2 Max) ScrolledTo(GuiRuntime gui, Panels panels, string key)
    {
        (float left, float right) = InspectorEdges(panels);
        for (int line = 0; line < 40; line++)
        {
            float foot = panels.PlaceOfMaterialItem("preview-fold")?.Min.Y ?? Height - 26f;
            if (panels.PlaceOfMaterialItem(key) is { } place && place.Max.Y < foot)
            {
                return place;
            }

            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At((left + right) / 2f, Height / 2f), -1f));
            Settle(gui, panels);
        }

        throw new Xunit.Sdk.XunitException($"the Inspector scrolled to its end shows no {key}");
    }

    /// <summary>
    /// A material file's UV1 Textures is a list of its textures to tick under Nothing and Everything, which stays
    /// open as they are ticked: each ticked is laid by the second UV set in the world and written to the file, and
    /// Nothing takes the value out of the file again.
    /// </summary>
    [Fact]
    public void AMaterialsUv1TexturesAreTickedInAList()
    {
        using var folder = new Folders();
        File.WriteAllText(Path.Combine(folder.Root, "Baked.mat"), """{ "abyssMaterial": 1 }""");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Saver.Root = folder.Root;
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.PreviewFolded = true;
        var panels = new Panels(editor);
        Settle(gui, panels);

        void Captured()
        {
            editor.Refresh();
            editor.Show();
            Settle(gui, panels);
        }

        string Baked() => File.ReadAllText(Path.Combine(folder.Root, "Baked.mat"));

        ClickOn(gui, panels, "assets/Baked.mat");
        Captured();
        MaterialId id = Assert.IsType<MaterialFileViewModel>(editor.Inspector.File).Material!.Id;

        Click(gui, panels, Center(ScrolledTo(gui, panels, "uv1-textures")));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("uv1-textures:Occlusion"))));
        Captured();
        Assert.Equal(StandardTextures.Occlusion, world.SpecOf(id).Uv1Textures);
        Assert.Contains("\"uv1_textures\": [\"occlusion\"]", Baked(), StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("uv1-textures:Base Color"))));
        Captured();
        Assert.Equal(StandardTextures.Color | StandardTextures.Occlusion, world.SpecOf(id).Uv1Textures);
        Assert.Contains("\"uv1_textures\": [\"base_color\", \"occlusion\"]", Baked(), StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("uv1-textures:Nothing"))));
        Captured();
        Assert.Equal(StandardTextures.None, world.SpecOf(id).Uv1Textures);
        Assert.DoesNotContain("uv1_textures", Baked(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A material file's color picked, then its image emptied from the slot's list, are two
    /// entries; Ctrl+Z takes back the image alone, and the file and the world keep the color.
    /// </summary>
    [Fact]
    public void AColorPickedThenAnImageEmptiedAreUndoneOneAtATime()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(
            Path.Combine(folder.Root, "Red.mat"),
            """{ "abyssMaterial": 1, "textures": { "base_color": "rock.png" } }""");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Saver.Root = folder.Root;
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);

        // Its picture folded away, so its rows have the room the test's window gives them.
        editor.PreviewFolded = true;
        var panels = new Panels(editor);
        Settle(gui, panels);

        void Captured()
        {
            editor.Refresh();
            editor.Show();
            Settle(gui, panels);
        }

        string Red() => File.ReadAllText(Path.Combine(folder.Root, "Red.mat"));

        ClickOn(gui, panels, "assets/Red.mat");
        Captured();
        MaterialFileViewModel red = Assert.IsType<MaterialFileViewModel>(editor.Inspector.File);
        Assert.NotNull(red.Material);
        MaterialId id = red.Material.Id;
        ColorViewModel? color = red.Material.ColorOf("base_color");
        Assert.NotNull(color);

        // Base Color is the sixth row under Shader, after the four switches and AlphaMode.
        (Vector2 Min, Vector2 Max) shader = Assert.NotNull(panels.PlaceOfMaterialItem("shader"));
        float pitch = Assert.NotNull(panels.PlaceOfMaterialItem("emissive_texture")).Min.Y - Assert.NotNull(panels.PlaceOfMaterialItem("base_color_texture")).Min.Y;
        Click(gui, panels, new Vector2(Center(shader).X, Center(shader).Y + (6 * pitch)));
        Assert.Same(color, Assert.IsType<ColorPickerViewModel>(panels.Picking).Color);

        Panels.PickerDrawing drawn = Assert.IsType<Panels.PickerDrawing>(panels.PickerDrawn);
        Click(gui, panels, (drawn.Square.Min.X + drawn.Square.Max.X) / 2f, drawn.Square.Max.Y - 4f);
        Captured();
        float picked = world.SpecOf(id).BaseColor.R;
        Assert.True(picked < 0.5f, $"the picker left red at {picked}");

        // The picker opens over the rows under the swatch, so it is closed first.
        Keys(gui, panels, Key.Enter);
        Assert.Null(panels.Picking);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("base_color_texture:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("base_color_texture:None"))));
        Captured();
        Assert.Equal(Assets.None, world.SpecOf(id).BaseColorTexture);
        Assert.Equal(2, editor.History.Count);

        Chord(gui, panels, Key.Z);
        Captured();

        Assert.Equal(1, editor.History.Count);
        Assert.Contains("\"base_color\": \"rock.png\"", Red(), StringComparison.Ordinal);
        Assert.NotEqual(Assets.None, world.SpecOf(id).BaseColorTexture);
        Assert.Equal(picked, world.SpecOf(id).BaseColor.R);
        Assert.Equal(ColorSpace.ToLinear(picked), color.Value.R, 5);
    }

    /// <summary>
    /// A material file dragged onto a row of the hierarchy draws that row's entity with it; onto the
    /// Material slot of the entity shown, every one picked; and one picked from the slot's list too.
    /// </summary>
    [Fact]
    public void AMaterialFileDroppedOnAnEntityDrawsItWithIt()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = MaterialProject(gui, folder);

        DragTo(gui, panels, Middle(panels, "assets/Red.mat"), Center(Assert.NotNull(panels.PlaceOfEntity(2))));
        Assert.Equal("Undo material Red", editor.History.UndoName);
        Assert.Equal(1, editor.History.Count);

        editor.Select(4);
        RedRead(editor, selected: 4, asTheEntitys: true);
        Settle(gui, panels);

        DragTo(gui, panels, Middle(panels, "assets/Red.mat"), Center(Assert.NotNull(panels.PlaceOfMaterialItem("material-slot"))));
        Assert.Equal(2, editor.History.Count);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("material-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("material-slot:Red.mat"))));
        Assert.Equal(3, editor.History.Count);
        Assert.Equal("Undo material Red", editor.History.UndoName);
    }

    /// <summary>
    /// A slot's list opens under it, as wide as the slot within its least and most, its search box with
    /// the keyboard: a mesh found by part of its name, in any case, and picked with Enter; Escape closing it
    /// with nothing picked; the arrows moving from what the slot holds to the next and Enter picking that.
    /// </summary>
    [Fact]
    public void ASlotsListIsSearchedAndPickedWithTheKeyboard()
    {
        using var folder = new Folders("pyramid.gltf");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [new ComponentSnapshot(new ComponentId(11), "Mesh3d", 24, false, true, [])])
        {
            Mesh = new MeshSnapshot(new MeshId((1UL << 56) | 1), "Cube"),
        });
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:pick"))));
        (Vector2 _, Vector2 slotEnd) = Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:pick"));
        (Vector2 search, Vector2 searchEnd) = Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:search"));
        float frame = ImGui.GetFrameHeight();
        Assert.True(search.Y > slotEnd.Y, "the list is under the slot");
        Assert.InRange(searchEnd.X - search.X, (frame * 14.5f) - (ImGui.GetStyle().WindowPadding.X * 2f) - 1f, frame * 22f);
        Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:Cube"));

        Type(gui, panels, "SPHE");
        Assert.Null(panels.PlaceOfMaterialItem("mesh-slot:Cube"));
        Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:Sphere"));
        Press(gui, panels, Key.Enter);
        Assert.Equal("Undo mesh Sphere", editor.History.UndoName);
        Assert.Null(panels.PlaceOfMaterialItem("mesh-slot:search"));
        int count = editor.History.Count;

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:pick"))));
        Press(gui, panels, Key.Escape);
        Assert.Null(panels.PlaceOfMaterialItem("mesh-slot:search"));
        Assert.Equal(count, editor.History.Count);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:pick"))));
        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.Enter);
        Assert.Equal(count + 1, editor.History.Count);
        Assert.StartsWith("Undo mesh ", editor.History.UndoName, StringComparison.Ordinal);
        Assert.NotEqual("Undo mesh Cube", editor.History.UndoName);
    }

    /// <summary>
    /// The Mesh 3D section's slot names the mesh an entity is drawn as; one picked from its list -
    /// the built-in ones under a heading of their own - is given as one change, and a model dropped
    /// on it gives its first mesh, as its import named it in its sidecar. Under the slot, Cast Shadows
    /// and Receive Shadows, the S of each Shadows the only two in the Inspector.
    /// </summary>
    [Fact]
    public void AMeshIsPickedFromItsSlotOrAModelDroppedOnIt()
    {
        using var folder = new Folders("pyramid.gltf");
        File.WriteAllText(Path.Combine(folder.Root, "pyramid.gltf" + AssetDatabase.Sidecar), """{ "version": 1, "guid": "b612f1ee9f5e49a0b04e2e28e9f37485", "meshes": ["Meshes/Pyramid"] }""");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [new ComponentSnapshot(new ComponentId(11), "Mesh3d", 24, false, true, [])])
        {
            Mesh = new MeshSnapshot(new MeshId((1UL << 56) | 1), "Cube"),
        });
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        Assert.Equal(2, AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], 'S')?.Places().Count(place => InInspector(place, left)));
        Centered(panels, "mesh-slot:pick");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("switch:NotShadowCaster"))));
        Assert.Equal("Undo add Not Shadow Caster", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:pick"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:Quad"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot:Sphere"))));
        Assert.Equal("Undo mesh Sphere", editor.History.UndoName);
        Assert.Equal(2, editor.History.Count);

        DragTo(gui, panels, Middle(panels, "assets/pyramid.gltf"), Center(Assert.NotNull(panels.PlaceOfMaterialItem("mesh-slot"))));
        Assert.Equal("Undo mesh pyramid › Pyramid", editor.History.UndoName);
        Assert.Equal(3, editor.History.Count);
    }

    /// <summary>
    /// A camera's section leaves out what Bevy works out for itself - its matrices - which Debug
    /// shows, and has its Exposure under its clipping planes.
    /// </summary>
    /// <remarks>
    /// Told apart by letters only one row has: the J of Computed Jitter, a number Bevy works out, and
    /// the z of the computed viewport's size; the E of Exposure; the N of Near and the W of MSAA
    /// Writeback.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACamerasComputedFieldsAreLeftOutAndItsExposureShown(bool debug)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var projections = new ComponentChoice(
            string.Empty,
            [
                new ChoiceVariant("Perspective", """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
                new ChoiceVariant("Orthographic", """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}"""),
            ]);
        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(3),
                    "Camera",
                    8,
                    true,
                    true,
                    [new FieldSnapshot("msaa_writeback", 0, FieldKind.F32, [1]), new FieldSnapshot("computed_jitter", 4, FieldKind.F32, [1.5])],
                    Choices: [new ChoiceSnapshot(new ComponentChoice("computed.old_viewport_size", [new ChoiceVariant("None", "\"None\"")]), "\"None\"")],
                    ComputedFields: ["computed", "computed_jitter"]),
                new ComponentSnapshot(new ComponentId(4), "Camera3d", 0, true, true, []),
                new ComponentSnapshot(
                    new ComponentId(5),
                    "Projection",
                    48,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(projections, """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.6,"near":0.1,"far":1000.0}}""")]),
                new ComponentSnapshot(new ComponentId(6), "Exposure", 4, true, true, [new FieldSnapshot("ev100", 0, FieldKind.F32, [9.7])]),
            ],
            null,
            "Root 1"));
        editor.Inspector.Debug = debug;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        IEnumerable<(Vector2 TopLeft, Vector2 BottomRight)> Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Where(place => InInspector(place, left)) ?? [];

        if (!debug)
        {
            Assert.Empty(Inspected('J'));
            Assert.Empty(Inspected('z'));
            float exposure = Assert.Single(Inspected('E')).TopLeft.Y;
            Assert.True(Assert.Single(Inspected('N')).TopLeft.Y < exposure, "under the clipping planes");
            Assert.True(exposure < Assert.Single(Inspected('W')).TopLeft.Y, "above the rest of the camera");
        }
    }

    /// <summary>
    /// A 3D camera's Color Grading is in its section, under a heading of its own, and so are its
    /// MSAA, Tonemapping and Deband Dither, each a list of its own, though each is an enum at no path.
    /// </summary>
    [Fact]
    public void ACamerasColorGradingIsHeadedInItsSection()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(new ComponentId(4), "Camera3d", 0, true, true, []),
                new ComponentSnapshot(
                    new ComponentId(5),
                    "Projection",
                    48,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(new ComponentChoice(string.Empty, [new ChoiceVariant("Perspective", null), new ChoiceVariant("Orthographic", null)]), """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.6,"near":0.1,"far":1000.0}}""")]),
                new ComponentSnapshot(
                    new ComponentId(6),
                    "Msaa",
                    4,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(new ComponentChoice(string.Empty, [new ChoiceVariant("Off", "\"Off\""), new ChoiceVariant("Sample4", "\"Sample4\"")]), "\"Sample4\"")]),
                new ComponentSnapshot(
                    new ComponentId(8),
                    "Tonemapping",
                    4,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(new ComponentChoice(string.Empty, [new ChoiceVariant("None", "\"None\""), new ChoiceVariant("TonyMcMapface", "\"TonyMcMapface\"")]), "\"None\"")]),
                new ComponentSnapshot(
                    new ComponentId(9),
                    "DebandDither",
                    4,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(new ComponentChoice(string.Empty, [new ChoiceVariant("Disabled", "\"Disabled\""), new ChoiceVariant("Enabled", "\"Enabled\"")]), "\"Disabled\"")]),
                new ComponentSnapshot(new ComponentId(7), "ColorGrading", 4, true, true, [new FieldSnapshot("global.exposure", 0, FieldKind.F32, [0])]),
            ],
            null,
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.Equal(["Camera"], editor.Inspector.Sections.Select(section => section.Title));
        (Vector2 msaa, _) = Assert.NotNull(panels.PlaceOfMaterialItem("choice:Msaa"));
        (Vector2 dither, _) = Assert.NotNull(panels.PlaceOfMaterialItem("choice:DebandDither"));
        Assert.True(msaa.Y < dither.Y, "each list a row of its own");
        Assert.Equal(3, new[] { "Msaa", "Tonemapping", "DebandDither" }.Select(name => panels.ChoiceIds[name]).Distinct().Count());
        (Vector2 heading, _) = Assert.NotNull(panels.PlaceOfMaterialItem("heading:Color Grading"));
        Assert.True(msaa.Y < heading.Y, "MSAA above Color Grading");
    }

    /// <summary>
    /// A struct's numbers that are not a vector's - Color Grading's global exposure, hue and the
    /// rest - fold under its name, closed, and open a row each; a vector's stay side by side.
    /// </summary>
    /// <remarks>
    /// Told apart by letters only one row has: the E of Exposure, the H of Hue, the b of Global -
    /// below the b of the Debug switch - and the X, Y and Z of the offset's axes.
    /// </remarks>
    [Fact]
    public void AStructsNumbersFoldOutARowEach()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(3),
                    "ColorGrading",
                    32,
                    true,
                    true,
                    [
                        new FieldSnapshot("global.exposure", 0, FieldKind.F32, [0]),
                        new FieldSnapshot("global.temperature", 4, FieldKind.F32, [0]),
                        new FieldSnapshot("global.tint", 8, FieldKind.F32, [0]),
                        new FieldSnapshot("global.hue", 12, FieldKind.F32, [0]),
                        new FieldSnapshot("global.post_saturation", 16, FieldKind.F32, [1]),
                        new FieldSnapshot("offset.x", 20, FieldKind.F32, [0]),
                        new FieldSnapshot("offset.y", 24, FieldKind.F32, [0]),
                        new FieldSnapshot("offset.z", 28, FieldKind.F32, [0]),
                    ]),
            ],
            null,
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        IEnumerable<(Vector2 TopLeft, Vector2 BottomRight)> Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Where(place => InInspector(place, left)) ?? [];

        Assert.Empty(Inspected('E'));
        Assert.Empty(Inspected('H'));
        float axes = Assert.Single(Inspected('X')).TopLeft.Y;
        Assert.Equal([axes, axes], [Assert.Single(Inspected('Y')).TopLeft.Y, Assert.Single(Inspected('Z')).TopLeft.Y]);

        (Vector2 b, Vector2 bEnd) = Inspected('b').MaxBy(place => place.TopLeft.Y);
        Click(gui, panels, (b.X + bEnd.X) / 2f, (b.Y + bEnd.Y) / 2f);
        Settle(gui, panels);

        float exposure = Assert.Single(Inspected('E')).TopLeft.Y;
        float hue = Assert.Single(Inspected('H')).TopLeft.Y;
        Assert.True(b.Y < exposure && exposure < hue, $"a row each, under Global: {b.Y}, {exposure}, {hue}");
    }

    /// <summary>
    /// A name being typed whose box goes out of sight - a search that no longer shows the file - is
    /// given as typed, as a click elsewhere gives it.
    /// </summary>
    [Fact]
    public void ANameWhoseBoxGoesIsGivenAsTyped()
    {
        using var folder = new Folders("pyramid.gltf", "models/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        ClickOn(gui, panels, "assets/pyramid.gltf");
        Keys(gui, panels, RenameKeys);
        Type(gui, panels, "cone");
        Assert.NotNull(editor.Project.Renaming);

        editor.Project.Search = "nothing";
        Settle(gui, panels);

        Assert.Null(editor.Project.Renaming);
        Assert.True(File.Exists(Path.Combine(folder.Root, "cone.gltf")));
    }
}
