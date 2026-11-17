using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Layers page's Sorting Layers in the editor: read as a game opens and told to the world,
/// written as each change is made, left alone where they cannot be read, and packed by a build.
/// </summary>
public sealed class SortingLayersViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-sorting-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SortingLayersViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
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

    private World Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_game, "assets")) });
        _worlds.Add(world);
        return world;
    }

    private static string Names(IEnumerable<SortingLayer> layers) => string.Join(", ", layers.Select(layer => layer.Name));

    /// <summary>
    /// A game opened is its layers, told to the world; one with none is Default alone and writes
    /// nothing until it is changed; the same game is not read again; with no game open, nothing changes.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsLayersToldToTheWorld()
    {
        World world = Project();
        var engine = new Counting(world);
        var sorting = new SortingLayersViewModel(engine);
        Assert.Equal("There is no game open, whose sorting layers these would be", sorting.WhyNot);
        Assert.Null(sorting.Add());
        Assert.False(sorting.SetAxis(SortAxis.Y));

        var written = new SortingLayers();
        written.Rename(written.Add().Id, "Front");
        written.Write(_game);
        sorting.Open(_game);
        Assert.Null(sorting.WhyNot);
        Assert.Equal("Default, Front", Names(sorting.Layers));
        Assert.Equal(1u, world.SortingLayerNamed("Front"));
        Assert.Equal(1, engine.Posted);

        sorting.Open(_game);
        Assert.Equal(1, engine.Posted);

        string other = Path.Combine(_game, "other");
        Directory.CreateDirectory(other);
        sorting.Open(other);
        Assert.Equal("Default", Names(sorting.Layers));
        Assert.Null(world.SortingLayerNamed("Front"));
        Assert.False(File.Exists(SortingLayers.FileIn(other)));
    }

    /// <summary>
    /// Each change is written to the file and told to the world: a layer added and picked, renamed,
    /// moved, its axis set, and taken away, the one after it picked in its place; what changes
    /// nothing is neither.
    /// </summary>
    [Fact]
    public void EachChangeIsWrittenAndToldToTheWorld()
    {
        World world = Project();
        var engine = new Counting(world);
        var sorting = new SortingLayersViewModel(engine);
        sorting.Open(_game);
        int told = engine.Posted;

        SortingLayer back = Assert.IsType<SortingLayer>(sorting.Add());
        Assert.Equal(back.Id, sorting.Picked);
        Assert.Equal("Back", sorting.Rename(back.Id, "Back"));
        SortingLayer front = Assert.IsType<SortingLayer>(sorting.Add());
        Assert.Equal("Front", sorting.Rename(front.Id, " Front "));
        Assert.Equal("Default, Back, Front", Names(SortingLayers.Read(_game).Layers));
        Assert.Equal(front.Id, world.SortingLayerNamed("Front"));
        Assert.Equal(told + 4, engine.Posted);

        Assert.Equal("Front", sorting.Rename(front.Id, "Front"));
        Assert.Equal("Front", sorting.Rename(front.Id, "  "));
        Assert.Equal("Default", sorting.Rename(SortingLayers.Default, "Ground"));
        Assert.Null(sorting.Rename(77, "Gone"));
        Assert.Equal(told + 4, engine.Posted);

        Assert.True(sorting.Move(front.Id, 1));
        Assert.False(sorting.Move(front.Id, 1));
        Assert.False(sorting.Move(SortingLayers.Default, 2));
        Assert.Equal("Default, Front, Back", Names(SortingLayers.Read(_game).Layers));

        Assert.True(sorting.SetAxis(SortAxis.Y));
        Assert.False(sorting.SetAxis(SortAxis.Y));
        Assert.Equal(SortAxis.Y, SortingLayers.Read(_game).Axis);
        Assert.Equal(told + 6, engine.Posted);

        Assert.True(sorting.Pick(front.Id));
        Assert.False(sorting.Pick(77));
        Assert.True(sorting.Remove(front.Id));
        Assert.Equal(back.Id, sorting.Picked);
        Assert.False(sorting.Remove(SortingLayers.Default));
        Assert.False(sorting.Remove(front.Id));
        Assert.True(sorting.Remove(back.Id));
        Assert.Null(sorting.Picked);
        Assert.Equal("Default", Names(SortingLayers.Read(_game).Layers));
        Assert.Null(world.SortingLayerNamed("Front"));
        Assert.Equal((string?)null, sorting.NameOf(front.Id));
        Assert.Equal("Default", sorting.NameOf(SortingLayers.Default));
    }

    /// <summary>
    /// A file that cannot be read is left as it is: the page says why, nothing changes, and the world
    /// sorts by Default alone.
    /// </summary>
    [Fact]
    public void LayersThatCannotBeReadAreLeftAsTheyAre()
    {
        World world = Project();
        var sorting = new SortingLayersViewModel(new Counting(world));
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(SortingLayers.FileIn(_game), "not json");

        sorting.Open(_game);
        Assert.StartsWith("settings/sorting.json could not be read, so it is left as it is and every sprite is drawn on Default: ", sorting.Problem, StringComparison.Ordinal);
        Assert.Equal(sorting.Problem, sorting.WhyNot);
        Assert.Null(sorting.Add());
        Assert.False(sorting.SetAxis(SortAxis.Y));
        Assert.Equal("not json", File.ReadAllText(SortingLayers.FileIn(_game)));
        Assert.Equal("Default", Names(sorting.Layers));
    }

    /// <summary>
    /// The editor reads a game's layers as its project is scanned, and a pack built carries them,
    /// which a game playing from it sorts by; a game with none packs none.
    /// </summary>
    [Fact]
    public void TheEditorOpensAGamesLayersAndPacksThem()
    {
        string assets = Path.Combine(_game, "assets");
        World world = Project();
        var editor = new EditorViewModel(new Counting(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        Assert.Equal("Default", Names(editor.Sorting.Layers));
        Assert.Null(editor.Sorting.WhyNot);

        string bare = Path.Combine(_game, "bare", Pack.Main);
        Built(editor, bare);
        using (Pack pack = Pack.Open(bare))
        {
            Assert.Equal(PackEntryKind.None, pack.Find(SortingLayers.PathName).Kind);
        }

        editor.Sorting.Rename(editor.Sorting.Add()!.Id, "Front");
        string packed = Path.Combine(_game, "build", Pack.Main);
        Built(editor, packed);
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find(SortingLayers.PathName).Kind);
        }

        Assert.Equal("Default, Front", Names(Player.Plan(Path.Combine(_game, "build"), []).Sorting.Layers));

        // Another editor opening the game reads what this one wrote.
        var again = new EditorViewModel(new Counting(Project()));
        again.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        Assert.Equal("Default, Front", Names(again.Sorting.Layers));
    }

    /// <summary>A pack built at <paramref name="path"/>, once what it waits for has landed.</summary>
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

    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }
}
