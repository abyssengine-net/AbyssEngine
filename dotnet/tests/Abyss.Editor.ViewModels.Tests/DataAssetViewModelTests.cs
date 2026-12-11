using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Data assets in the editor: a file of its own kind in the Project panel, made under the assets as
/// its kind starts, listed for a slot of its kind; picked, its fields as the Inspector's rows, each
/// edit written at once, read again by the world and undone, a drag one change; one of a kind no
/// script declares said and left alone; one written outside the editor shown again; and packed as
/// its bytes, with what it names.
/// </summary>
public sealed class DataAssetViewModelTests : IDisposable
{
    private const string Kind = "Tests.Gem";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-data-asset-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public DataAssetViewModelTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/gems/Ruby.asset", """{"abyssAsset": 1, "type": "Tests.Gem", "fields": {"Shine": 0.75, "Price": 120, "Name": "Ruby"}}""");
        Make("assets/gems/Odd.asset", """{"abyssAsset": 1, "type": "Tests.Gone", "fields": {}}""");
        Make("assets/prefabs/ruby.prefab", """{"abyssScene": 1, "entities": []}""");
        Make("scripts/Gem.cs", "struct Gem { }");
    }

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

    /// <summary>A kind of data asset as a game's code would declare it, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Gem
    {
        public float Shine;
        public int Price;
        public PrefabRef Model;
        public FixedText32 Name;
    }

    private string Assets => Path.Combine(_game, "assets");

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private void Make(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), text);
    }

    /// <summary>An editor on a world that has the kind, its project browser on the game's folders, a capture having said so.</summary>
    private (EditorViewModel Editor, World World) Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.RegisterDataAsset(
            [new ComponentFieldSpec("Shine", 0, FieldKind.F32, 1), new ComponentFieldSpec("Price", 4, FieldKind.I32, 1), new ComponentFieldSpec("Model", 8, FieldKind.U64, 2), new ComponentFieldSpec("Name", 24, FieldKind.U8, 32)],
            [new FieldHint("Shine") { Range = new FieldRange(0, 1) }, new FieldHint("Model") { Asset = FieldAsset.Prefab }, new FieldHint("Name") { Text = true }],
            Kind,
            "Gem",
            "Treasure/Stones",
            new Gem { Shine = 0.5f, Price = 10 });
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        Shown(editor);
        return (editor, world);
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private static DataAssetFileViewModel Picked(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt(path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == path);
        Shown(editor);
        return Assert.IsType<DataAssetFileViewModel>(editor.Inspector.File);
    }

    private static Gem Read(World world, string asset) =>
        world.Data(new AssetRef<Gem>(world.SceneLoader.Database.IdOf(asset)));

    /// <summary>
    /// A data asset is a file of its own kind; one is made under the assets as its kind starts,
    /// renamed at once, and nowhere else; a slot of the kind lists each of that kind and no other.
    /// </summary>
    [Fact]
    public void ADataAssetIsMadeUnderTheAssetsAndListedForItsKind()
    {
        (EditorViewModel editor, _) = Editor();
        ProjectViewModel project = editor.Project;
        DataAssetType gem = Assert.Single(project.DataAssetTypes);
        Assert.Equal("Treasure/Stones/Gem", gem.MenuPath);

        AssetEntryViewModel ruby = project.Entries.Single(entry => entry.Path == "assets/gems/Ruby.asset");
        Assert.Equal((AssetFlavor.DataAsset, true, true, false), (ruby.Flavor, ruby.IsDataAsset, ruby.Usable, ruby.HasAction));
        Assert.Equal(["DataAsset"], ruby.Kinds);
        Assert.Equal(Kind, project.DataAssetKindOf(ruby));
        Assert.Equal(["gems/Ruby.asset"], project.DataAssets(Kind));

        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.Equal("A data asset is made in the assets folder", project.Making.WhyNoDataAsset);
        Assert.Null(project.Making.NewDataAsset(gem));

        project.OpenFolder(project.FolderAt("assets/gems")!);
        FileChange made = project.Making.NewDataAsset(gem)!;
        Assert.True(made.Done);
        Assert.Equal("made the Gem assets/gems/NewGem.asset", made.Said);
        Assert.Equal(DataAssetFile.New(gem), File.ReadAllText(In("assets/gems/NewGem.asset")));
        Assert.Same(project.Picked, project.Renaming);
        project.EndRename(false);
        Assert.Equal(["gems/NewGem.asset", "gems/Ruby.asset"], project.DataAssets(Kind));
        Assert.Equal("made the Rare Gem! assets/gems/NewRareGem.asset", project.Making.NewDataAsset(gem with { Title = "Rare Gem!" })!.Said);
        project.EndRename(false);
        Assert.Empty(project.DataAssets("Tests.Other"));
    }

    /// <summary>
    /// Picked, its fields are the Inspector's rows, headed by its kind; an edit is written at once and
    /// read by the world again, undone puts the file back, a drag is one change, and text is typed.
    /// </summary>
    [Fact]
    public void APickedDataAssetIsEditedAndUndone()
    {
        (EditorViewModel editor, World world) = Editor();
        DataAssetFileViewModel ruby = Picked(editor, "assets/gems/Ruby.asset");
        Assert.Equal(("Gem", null), (ruby.Kind, ruby.Problem));

        // Ticked Addressable under its header, it has a key, typed by its kind.
        AddressViewModel address = Assert.IsType<AddressViewModel>(ruby.Address);
        address.Addressable = true;
        Assert.Equal(("gems/Ruby.asset", "Addresses.Gems.Ruby"), (address.Address, address.Key));

        ComponentViewModel fields = Assert.IsType<ComponentViewModel>(ruby.Component);
        Assert.Equal(["Shine", "Price", "Model", "Name"], fields.Fields.Select(field => field.Name));
        Assert.Equal(120, Read(world, "gems/Ruby.asset").Price);

        string before = File.ReadAllText(In("assets/gems/Ruby.asset"));
        int history = editor.History.Count;
        fields.Fields.Single(field => field.Name == "Price").Values[0].Value = 150.0;
        Assert.Equal(history + 1, editor.History.Count);
        Assert.Equal("Undo Gem.Price", editor.History.UndoName);
        Assert.Contains("\"Price\": 150", File.ReadAllText(In("assets/gems/Ruby.asset")), StringComparison.Ordinal);
        Assert.Equal(150, Read(world, "gems/Ruby.asset").Price);

        editor.History.Undo.Execute();
        Assert.Equal(before, File.ReadAllText(In("assets/gems/Ruby.asset")));
        Assert.Equal(120, Read(world, "gems/Ruby.asset").Price);
        Assert.Equal(120.0, fields.Fields.Single(field => field.Name == "Price").Values[0].Value);

        // A drag is one change.
        int dragged = editor.History.Count;
        fields.Fields.Single(field => field.Name == "Shine").Values[0].Value = 0.8;
        editor.History.Hold(5);
        fields.Fields.Single(field => field.Name == "Shine").Values[0].Value = 0.9;
        editor.History.Hold(5);
        editor.History.Hold(0);
        Assert.Equal(dragged + 1, editor.History.Count);
        Assert.Equal(0.9f, Read(world, "gems/Ruby.asset").Shine, 3);

        // Text typed, too long refused.
        FieldViewModel name = fields.Fields.Single(field => field.Name == "Name");
        Assert.Equal(("Ruby", 32), (name.TextValue, name.TextRoom));
        Assert.True(name.UseText("Star Ruby"));
        Assert.Equal("Star Ruby", Read(world, "gems/Ruby.asset").Name.ToString());
        Assert.Equal("Undo Gem.Name", editor.History.UndoName);
        Assert.NotNull(name.WhyNotText(new string('x', 33)));
        Assert.False(name.UseText(new string('x', 33)));
    }

    /// <summary>
    /// One of a kind no script declares is said, and has no rows; one written outside the editor is
    /// shown again and read by the world again.
    /// </summary>
    [Fact]
    public void AnUnknownKindIsSaidAndAFileWrittenOutsideIsShownAgain()
    {
        (EditorViewModel editor, World world) = Editor();
        DataAssetFileViewModel odd = Picked(editor, "assets/gems/Odd.asset");
        Assert.Equal(("Data Asset", "Tests.Gone"), (odd.Kind, odd.Named));
        Assert.Null(odd.Component);
        Assert.Contains("which no script of the game's declares", odd.Problem, StringComparison.Ordinal);

        DataAssetFileViewModel ruby = Picked(editor, "assets/gems/Ruby.asset");
        Assert.Equal(120, Read(world, "gems/Ruby.asset").Price);
        File.WriteAllText(In("assets/gems/Ruby.asset"), """{"abyssAsset": 1, "type": "Tests.Gem", "fields": {"Price": 7}}""");
        editor.DataAssetSaved("gems/Ruby.asset");
        Assert.Equal(7.0, ruby.Component!.Fields.Single(field => field.Name == "Price").Values[0].Value);
        Assert.Equal(7, Read(world, "gems/Ruby.asset").Price);
    }

    /// <summary>
    /// A pack carries each data asset of a kind the game declares as its bytes, and what it names; a
    /// game playing from it reads it; one of a kind no script declares is left out, and said.
    /// </summary>
    [Fact]
    public void APackCarriesDataAssetsAndWhatTheyName()
    {
        (EditorViewModel editor, World world) = Editor();
        DataAssetFileViewModel ruby = Picked(editor, "assets/gems/Ruby.asset");
        ruby.Component!.Fields.Single(field => field.Name == "Model").Refer(editor.Project.Database.IdOf("prefabs/ruby.prefab"));
        Assert.Contains("\"path\": \"prefabs/ruby.prefab\"", File.ReadAllText(In("assets/gems/Ruby.asset")), StringComparison.Ordinal);

        string packed = Path.Combine(_game, "build", Pack.Main);
        editor.Pack.Start(packed);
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
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.DataAsset, pack.Find("gems/Ruby.asset").Kind);
            Assert.Equal(PackEntryKind.Prefab, pack.Find("prefabs/ruby.prefab").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("gems/Odd.asset").Kind);
        }

        Assert.Contains(editor.Pack.Last!.Notes, note => note.StartsWith("gems/Odd.asset is a Tests.Gone, which no script of the game's declares", StringComparison.Ordinal));

        string assets = Path.Combine(_game, "build", "assets");
        Directory.CreateDirectory(assets);
        using World played = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        played.RegisterDataAsset(
            [new ComponentFieldSpec("Shine", 0, FieldKind.F32, 1), new ComponentFieldSpec("Price", 4, FieldKind.I32, 1), new ComponentFieldSpec("Model", 8, FieldKind.U64, 2), new ComponentFieldSpec("Name", 24, FieldKind.U8, 32)],
            [],
            Kind,
            "Gem",
            "Treasure/Stones",
            new Gem());
        played.MountPack(packed);
        Gem read = played.Data(new AssetRef<Gem>(editor.Project.Database.IdOf("gems/Ruby.asset")));
        Assert.Equal((120, "Ruby", editor.Project.Database.IdOf("prefabs/ruby.prefab")), (read.Price, read.Name.ToString(), read.Model.Id));
        Assert.NotNull(world);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
