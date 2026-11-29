using System.Buffers.Binary;
using System.IO.Compression;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Localized assets in the editor: made beside an image, a sound or a font from its menu, what used
/// the file using it instead as one undo, each language given its file in the Inspector, and packed
/// with the files it shows, an add-on group's a language at a time.
/// </summary>
public sealed class LocalizedAssetEditorTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("7a2c4e6f8b0d4f1a9c3e5d7b1f2a4c60"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-localized-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LocalizedAssetEditorTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "ui"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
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
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Create Localized Asset makes one beside an image, named as it is, the image its default, and
    /// picks it: a localized image the Project lists with the slots of its kind; nothing using the image,
    /// nothing is asked. A scene is no file to make one of.
    /// </summary>
    [Fact]
    public void CreateLocalizedAssetMakesOneBesideItsFile()
    {
        Write("ui/flag.png", Png(4));
        Write("scenes/Main.scene", SceneJson.ToJson(new SceneDocument()));
        (EditorViewModel editor, _) = Editor();
        ProjectViewModel project = editor.Project;

        FileChange made = editor.CreateLocalized(Entry(editor, "assets/ui/flag.png"))!;
        Assert.True(made.Done);
        Assert.Equal("made the localized asset assets/ui/flag.localized, showing flag.png in every language until one is given its own", made.Said);
        LocalizedAsset asset = LocalizedAsset.Parse(File.ReadAllText(In("ui/flag.localized")));
        Assert.Equal(new LocalizedFile("ui/flag.png", project.Database.IdOf("ui/flag.png")), asset.Default);
        Assert.Empty(asset.Languages);

        AssetEntryViewModel picked = Assert.IsType<AssetEntryViewModel>(project.Picked);
        Assert.Equal(("assets/ui/flag.localized", AssetFlavor.Localized, true, LocalizedKind.Image, true), (picked.Path, picked.Flavor, picked.IsLocalized, picked.Localizes, picked.Usable));
        Assert.Equal(["Localized", "LocalizedAsset"], picked.Kinds);
        Assert.StartsWith("a localized image: shows the file of the language", picked.Report, StringComparison.Ordinal);
        Assert.Equal(["ui/flag.localized"], project.LocalizedOf(LocalizedKind.Image));
        Assert.Empty(project.LocalizedOf(LocalizedKind.Sound));
        Assert.Equal(LocalizedKind.Image, project.LocalizedKindOf("ui/flag.localized"));

        Shown(editor);
        Assert.Null(editor.LocalizedAsked);

        // A second is numbered; a scene is not one of its files.
        Assert.Equal("assets/ui/flag1.localized", editor.CreateLocalized(Entry(editor, "assets/ui/flag.png"))!.To);
        Assert.Null(project.Making.NewLocalizedAsset(Entry(editor, "assets/scenes/Main.scene")));
    }

    /// <summary>
    /// Its Inspector has a row for each of the game's languages but the default: a file of another kind
    /// refused, said; one given, written at once as one change, undone; Find by Name fills the empty
    /// rows from files named after the default and their codes, as one change; and a language the file
    /// names that the game does not have is a row of its own.
    /// </summary>
    [Fact]
    public void TheInspectorGivesEachLanguageItsFile()
    {
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru", "de", "ja"], Default = "en" }.Write(_game);
        Write("ui/flag.png", Png(4));
        Write("ui/flag-ru.png", Png(8));
        Write("ui/flag.de.png", Png(8));
        Write("ui/ja/flag.png", Png(8));
        Write("ui/voice.wav", [0]);
        Write("ui/flag.localized", new LocalizedAsset(new LocalizedFile("ui/flag.png", AssetGuid.None)).ToJson());
        (EditorViewModel editor, _) = Editor();
        LocalizedAssetViewModel flag = Picked(editor, "assets/ui/flag.localized");
        Assert.Equal(("Localized Image", "ui/flag.png"), (flag.Kind, flag.Default));
        Assert.Equal(["ru", "de", "ja"], flag.Languages.Select(language => language.Code));
        Language russian = Language.Of("ru");

        int history = editor.History.Count;
        Assert.False(flag.SetFile(russian, "ui/voice.wav"));
        Assert.Equal("voice.wav is a sound, and this is a localized image", flag.Refused);
        Assert.False(flag.SetFile(russian, "ui/flag.localized"));
        Assert.Equal("flag.localized is a localized asset itself", flag.Refused);
        Assert.Equal(history, editor.History.Count);

        string before = File.ReadAllText(In("ui/flag.localized"));
        Assert.True(flag.SetFile(russian, "ui/flag-ru.png"));
        Assert.Null(flag.Refused);
        Assert.Equal((history + 1, "Undo flag.localized Russian"), (editor.History.Count, editor.History.UndoName));
        Assert.Equal("ui/flag-ru.png", LocalizedAsset.Parse(File.ReadAllText(In("ui/flag.localized"))).Languages["ru"].Path);
        Assert.Equal(editor.Project.Database.IdOf("ui/flag-ru.png"), LocalizedAsset.Parse(File.ReadAllText(In("ui/flag.localized"))).Languages["ru"].Id);
        Assert.False(flag.SetDefault("ui/voice.wav"));
        Assert.Equal("voice.wav is a sound, and this is a localized image", flag.Refused);

        editor.History.Undo.Execute();
        Assert.Equal(before, File.ReadAllText(In("ui/flag.localized")));
        Assert.Null(flag.FileOf(russian));
        editor.History.Redo.Execute();
        Assert.Equal("ui/flag-ru.png", flag.FileOf(russian));

        // By name, the rows with none: German beside it with a point, Japanese in a folder of its code.
        history = editor.History.Count;
        Assert.Equal(2, flag.FindByName());
        Assert.Equal(("ui/flag.de.png", "ui/ja/flag.png", "ui/flag-ru.png"), (flag.FileOf(Language.Of("de")), flag.FileOf(Language.Of("ja")), flag.FileOf(russian)));
        Assert.Equal((history + 1, "Undo flag.localized files by name"), (editor.History.Count, editor.History.UndoName));
        Assert.Equal(0, flag.FindByName());

        // Emptied, a row shows the default; a language the game does not have is its own row.
        Assert.True(flag.SetFile(Language.Of("de"), null));
        Assert.Null(flag.FileOf(Language.Of("de")));
        File.WriteAllText(In("ui/flag.localized"), """{ "default": "ui/flag.png", "languages": { "fr": "ui/flag-ru.png" } }""");
        flag.Reread(File.ReadAllText(In("ui/flag.localized")));
        Assert.Equal(["ru", "de", "ja", "fr"], flag.Languages.Select(language => language.Code));
        Assert.False(flag.IsGameLanguage(Language.Of("fr")));
        flag.Reread("not json");
        Assert.NotNull(flag.Problem);
        Assert.Equal("Localized Asset", flag.Kind);
    }

    /// <summary>
    /// What a file is named by is rewritten naming the localized asset: JSON by its whole path and its
    /// identity, a stylesheet's font by an <c>@font-face</c>'s <c>url()</c>, with any quotes or none, or
    /// <c>src</c>, and an image its rules name the same ways; a longer path or a localized asset's own
    /// file is left as it is.
    /// </summary>
    [Fact]
    public void AUseIsRewrittenNamingTheLocalizedAsset()
    {
        var from = new LocalizedFile("ui/flag.png", new AssetGuid(Guid.Parse("11111111111141118111111111111111")));
        var to = new LocalizedFile("ui/flag.localized", new AssetGuid(Guid.Parse("22222222222242228222222222222222")));
        Assert.Equal(
            """{ "image": "ui/flag.localized", "guid": "22222222222242228222222222222222", "other": "ui/flag.png.bak" }""",
            LocalizedUses.InJson("""{ "image": "ui/flag.png", "guid": "11111111111141118111111111111111", "other": "ui/flag.png.bak" }""", from, to));
        Assert.Equal(
            """@font-face { font-family: "A"; src: url("f/a.localized"); } @font-face { src: url( f/a.localized ); } @font-face { src: url('f/a.localized'); } @font-face { src: "f/a.localized"; } @font-face { src: url("f/a.ttf2"); }""",
            LocalizedUses.InSheet("menu.css", """@font-face { font-family: "A"; src: url("f/a.ttf"); } @font-face { src: url( f/a.ttf ); } @font-face { src: url('f/a.ttf'); } @font-face { src: "f/a.ttf"; } @font-face { src: url("f/a.ttf2"); }""", "f/a.ttf", "f/a.localized"));
        Assert.Equal(
            """.a { background-image: url("ui/flag.localized"); } .b { background: red url(ui/flag.localized); } .c { -bevy-image: 'ui/flag.localized'; } .d { -bevy-image: "ui/flag.png.bak"; }""",
            LocalizedUses.InSheet("menu.css", """.a { background-image: url("ui/flag.png"); } .b { background: red url(ui/flag.png); } .c { -bevy-image: 'ui/flag.png'; } .d { -bevy-image: "ui/flag.png.bak"; }""", "ui/flag.png", "ui/flag.localized"));

        // A sheet in a folder names it from there, or from the root after a slash, and is written
        // as it was; one naming another file of the same name elsewhere is left as it is.
        Assert.Equal(
            """.a { background-image: url("flag.localized"); } .b { -bevy-image: "/ui/flag.localized"; } .c { -bevy-image: url(../ui/flag.localized); } .d { -bevy-image: "art/flag.png"; }""",
            LocalizedUses.InSheet("ui/menu.css", """.a { background-image: url("flag.png"); } .b { -bevy-image: "/ui/flag.png"; } .c { -bevy-image: url(../ui/flag.png); } .d { -bevy-image: "art/flag.png"; }""", "ui/flag.png", "ui/flag.localized"));
        Assert.Null(LocalizedUses.Rewritten("ui/a.mat", """{ "textures": {} }""", from, to));
        Assert.False(LocalizedUses.Names("ui/other.localized"));
        Assert.True(LocalizedUses.Names("ui/menu.css"));
        Assert.False(LocalizedUses.Names("ui/notes.txt"));
    }

    /// <summary>
    /// Asked after it is made, what uses the image - a sprite of the open scene, a prefab, a material
    /// and a stylesheet - uses the localized asset instead, as one step of the undo, each file written
    /// and the sprite drawing it; undone, each is as it was. Only Create It changes nothing.
    /// </summary>
    [Fact]
    public void UseItThereHasEveryUseUseTheLocalizedAssetAsOneStep()
    {
        Write("ui/flag.png", Png(4));
        Write("ui/menu.css", ".flag { background-image: url(\"flag.png\"); }");
        AssetDatabase database = AssetDatabase.Open(Assets);
        AssetGuid flagId = database.IdOf("ui/flag.png");
        var shop = new SceneDocument();
        shop.Assets.Add(new SceneAsset { Name = "flag", Kind = SceneAssetKind.Image, Path = "ui/flag.png", Guid = flagId });
        Write("ui/shop.prefab", SceneJson.ToJson(shop));
        Write("ui/flag.mat", $$"""{ "abyssMaterial": 1, "ids": { "base_color": "{{flagId}}" }, "textures": { "base_color": "ui/flag.png" } }""");
        Write("ui/kept.localized", new LocalizedAsset(new LocalizedFile("ui/flag.png", flagId)).ToJson());

        (EditorViewModel editor, World world) = Editor();
        ulong made = 0;
        editor.Maker = (into, document) => made = SceneFile.Apply(into, document).Entities[0];
        Shown(editor);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[0], null));
        Shown(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == made));
        Shown(editor);
        ((SpriteImageRow)Assert.Single(editor.Inspector.Sections, section => section.Title == "Sprite").Rows![0]).Set("ui/flag.png");
        Assert.Equal("ui/flag.png", world.PathOf(world.SpriteImage(made)!.Value));

        string[] files = ["ui/menu.css", "ui/shop.prefab", "ui/flag.mat", "ui/kept.localized"];
        Dictionary<string, string> was = files.ToDictionary(file => file, file => File.ReadAllText(In(file)));
        editor.CreateLocalized(Entry(editor, "assets/ui/flag.png"));
        Shown(editor);
        LocalizedQuestion asked = Assert.IsType<LocalizedQuestion>(editor.LocalizedAsked);
        Assert.Equal((true, 1), (asked.Counted, asked.InOpen));
        Assert.Equal(["the open scene", "flag.mat", "menu.css", "shop.prefab"], asked.Everywhere);

        int history = editor.History.Count;
        editor.UseLocalizedThere();
        Shown(editor);
        Assert.Null(editor.LocalizedAsked);
        Assert.Equal((history + 1, "Undo use flag.localized"), (editor.History.Count, editor.History.UndoName));
        AssetGuid localizedId = editor.Project.Database.IdOf("ui/flag.localized");
        Assert.Equal(".flag { background-image: url(\"flag.localized\"); }", File.ReadAllText(In("ui/menu.css")));
        Assert.Contains("\"ui/flag.localized\"", File.ReadAllText(In("ui/shop.prefab")), StringComparison.Ordinal);
        Assert.Contains($"\"{localizedId}\"", File.ReadAllText(In("ui/shop.prefab")), StringComparison.Ordinal);
        Assert.DoesNotContain("ui/flag.png", File.ReadAllText(In("ui/flag.mat")), StringComparison.Ordinal);
        Assert.Equal(was["ui/kept.localized"], File.ReadAllText(In("ui/kept.localized")));
        Assert.Equal("ui/flag.localized", world.PathOf(world.SpriteImage(made)!.Value));

        editor.History.Undo.Execute();
        Shown(editor);
        foreach (string file in files)
        {
            Assert.Equal(was[file], File.ReadAllText(In(file)));
        }

        Assert.Equal("ui/flag.png", world.PathOf(world.SpriteImage(made)!.Value));

        // Only Create It: nothing changed, nothing more asked.
        editor.CreateLocalized(Entry(editor, "assets/ui/flag.png"));
        Shown(editor);
        Assert.NotNull(editor.LocalizedAsked);
        history = editor.History.Count;
        editor.OnlyCreateLocalized();
        Assert.Null(editor.LocalizedAsked);
        Assert.Equal(history, editor.History.Count);
        Assert.Equal(was["ui/flag.mat"], File.ReadAllText(In("ui/flag.mat")));
    }

    /// <summary>
    /// Built, a localized asset that ships is in the pack with every file it shows, as JSON naming them
    /// by their paths; a file it names that the project does not have, and a language the game does
    /// not, are said; an addressable one has a key of its default's kind.
    /// </summary>
    [Fact]
    public void ALocalizedAssetShipsWithEveryFileItShows()
    {
        new ProjectStamp(EngineVersion.Current) { Game = Game }.Write(_game);
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru", "de"], Default = "en" }.Write(_game);
        Write("ui/flag.png", Png(4));
        Write("ui/flag-ru.png", Png(8));
        AssetDatabase database = AssetDatabase.Open(Assets);
        var asset = new LocalizedAsset(new LocalizedFile("ui/flag.png", database.IdOf("ui/flag.png")));
        asset.Languages["ru"] = new LocalizedFile("ui/flag-ru.png", database.IdOf("ui/flag-ru.png"));
        asset.Languages["de"] = new LocalizedFile("ui/flag-de.png", AssetGuid.None);
        asset.Languages["fr"] = new LocalizedFile("ui/flag-ru.png", AssetGuid.None);
        Write("ui/flag.localized", asset.ToJson());
        database = AssetDatabase.Open(Assets);
        database.SetAddress("ui/flag.localized", new AssetAddress("ui/flag.localized", null, AssetAddress.DefaultGroup));
        database.SetAddress("ui/flag.png", new AssetAddress("ui/flag.png", null, AssetAddress.DefaultGroup));

        // The image keeps its key; the localized asset of its name is the one named apart.
        Assert.Equal(("Addresses.Ui.Flag", "Addresses.Ui.FlagLocalized"), (database.KeyOf("ui/flag.png"), database.KeyOf("ui/flag.localized")));

        (EditorViewModel editor, _) = Editor(database);
        Built(editor, Path.Combine(_game, "build", Pack.Main));
        PackBuilt built = editor.Pack.Last!;
        Assert.Contains("ui/flag.localized names ui/flag-de.png for German (de), which is not in the project", built.Notes);
        Assert.Contains("ui/flag.localized names ui/flag-ru.png for French (fr), which is not one of the game's languages", built.Notes);

        using Pack main = Pack.Open(Path.Combine(_game, "build", Pack.Main));
        Assert.Equal(PackEntryKind.Localized, main.Find("ui/flag.localized").Kind);
        LocalizedAsset packed = LocalizedAsset.Parse(System.Text.Encoding.UTF8.GetString(main.Read("ui/flag.localized")!));
        Assert.Equal(("ui/flag.png", AssetGuid.None, "ui/flag-ru.png"), (packed.Default.Path, packed.Default.Id, packed.Languages["ru"].Path));
        Assert.Equal(PackEntryKind.Image, main.Find("ui/flag.png").Kind);
        Assert.Equal(PackEntryKind.Image, main.Find("ui/flag-ru.png").Kind);
        Assert.Contains("ui/flag.localized", AssetCatalog.Read(main).Entries.Select(entry => entry.Path));
    }

    /// <summary>
    /// One in an add-on group is in the group's pack of each language, with the file that language
    /// shows - its own, else the default - beside the language's strings, each an add-on listing it;
    /// the group has no pack of its own, and the main pack holds none of it.
    /// </summary>
    [Fact]
    public void AnAddOnGroupsLocalizedAssetIsPackedALanguageAtATime()
    {
        new ProjectStamp(EngineVersion.Current) { Game = Game }.Write(_game);
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru", "de"], Default = "en" }.Write(_game);
        new AddOnSettings { HashedNames = false }.Write(_game);
        Write("voices/intro.wav", Wav(0.25f));
        Write("voices/intro-ru.wav", Wav(0.5f));
        AssetDatabase database = AssetDatabase.Open(Assets);
        var asset = new LocalizedAsset(new LocalizedFile("voices/intro.wav", database.IdOf("voices/intro.wav")));
        asset.Languages["ru"] = new LocalizedFile("voices/intro-ru.wav", database.IdOf("voices/intro-ru.wav"));
        Write("voices/intro.localized", asset.ToJson());
        database = AssetDatabase.Open(Assets);
        database.SetAddress("voices/intro.localized", new AssetAddress("voices/intro.localized", null, "Voices"));
        Assert.Equal("Addresses.Voices.Intro", database.KeyOf("voices/intro.localized"));
        var groups = new AddressableSettings();
        groups.Add("Voices");
        groups.AddOns.Add("Voices");
        groups.Write(_game);

        (EditorViewModel editor, _) = Editor(database);
        string addOns = Path.Combine(_game, "build-addons");
        Built(editor, Path.Combine(_game, "build", Pack.Main));
        Assert.Equal(
            ["catalog.json", "voices-de.abypack", "voices-en.abypack", "voices-ru.abypack"],
            Directory.EnumerateFiles(addOns).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(editor.Pack.Last!.Notes, note => note.Contains("in no pack", StringComparison.Ordinal) || note.Contains("left out", StringComparison.Ordinal));

        foreach ((string language, string shown, string other) in new[] { ("ru", "voices/intro-ru.wav", "voices/intro.wav"), ("en", "voices/intro.wav", "voices/intro-ru.wav"), ("de", "voices/intro.wav", "voices/intro-ru.wav") })
        {
            using Pack pack = Pack.Open(Path.Combine(addOns, $"voices-{language}.abypack"));
            Assert.Equal(PackEntryKind.Localized, pack.Find("voices/intro.localized").Kind);
            Assert.Equal(PackEntryKind.Audio, pack.Find(shown).Kind);
            Assert.Equal(PackEntryKind.None, pack.Find(other).Kind);
            Assert.Equal(new PackStamp(Game, PackStamp.Of(pack)!.Value.Pack, $"Voices ({language})"), PackStamp.Of(pack));
        }

        AddOnList list = AddOnList.Parse(File.ReadAllText(Path.Combine(addOns, AddOnList.FileName)));
        AddOn russian = list.AddOns.Single(addOn => addOn.Name == "Voices (ru)");
        Assert.Equal(("ru", "Voices"), (russian.Language, russian.Group));
        Assert.Equal(["voices/intro.localized"], russian.Catalog.Entries.Select(entry => entry.Path));

        using Pack main = Pack.Open(Path.Combine(_game, "build", Pack.Main));
        Assert.Equal(PackEntryKind.None, main.Find("voices/intro.localized").Kind);
        Assert.Equal(PackEntryKind.None, main.Find("voices/intro.wav").Kind);
    }

    private (EditorViewModel Editor, World World) Editor(AssetDatabase? database = null)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, database ?? AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        Shown(editor);
        return (editor, world);
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private static AssetEntryViewModel Entry(EditorViewModel editor, string path) =>
        editor.Project.Entries.Single(entry => entry.Path == path);

    private static LocalizedAssetViewModel Picked(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt(path[..path.LastIndexOf('/')])!);
        project.Picked = Entry(editor, path);
        Shown(editor);
        return Assert.IsType<LocalizedAssetViewModel>(editor.Inspector.File);
    }

    private static void Built(EditorViewModel editor, string path)
    {
        editor.Pack.Start(path);
        editor.Pack.Pump();
        for (int round = 0; round < 2; round++)
        {
            editor.Textures.Finish();
            editor.Models.Finish();
            editor.Clips.Finish();
            editor.Variants.Finish();
            editor.Show();
        }

        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));
    }

    private string In(string path) => Path.Combine(Assets, path.Replace('/', Path.DirectorySeparatorChar));

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), text);
    }

    private void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllBytes(In(path), bytes);
    }

    /// <summary>A WAV of <paramref name="seconds"/> of silence, one channel of 16 bits at 8,000 a second.</summary>
    private static byte[] Wav(float seconds)
    {
        int data = (int)(seconds * 8000) * 2;
        using var wav = new MemoryStream();
        using var writer = new BinaryWriter(wav);
        writer.Write("RIFF"u8);
        writer.Write(36 + data);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(data);
        writer.Write(new byte[data]);
        writer.Flush();
        return wav.ToArray();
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

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
