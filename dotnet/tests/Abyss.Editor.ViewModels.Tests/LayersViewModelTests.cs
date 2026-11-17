using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' layers in the editor: read as a game opens and told to the world, each name
/// written and told as it is let go of, never two the same nor Default renamed, what the game's code
/// calls each said beside it, and a file that cannot be read left alone.
/// </summary>
public sealed class LayersViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-layers-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LayersViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets"));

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
        World world = World.Create();
        _worlds.Add(world);
        return world;
    }

    /// <summary>
    /// A game opened is its layers, told to the world; one with none has Default alone and writes
    /// nothing until one is named; each name is written and told, called in code as the build writes
    /// it; one taken, Default, or not a name is refused, and with no game nothing changes.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsLayersToldAndEachNameWritten()
    {
        World world = Project();
        var engine = new Counting(world);
        var layers = new LayersViewModel(engine);
        Assert.Equal("There is no game open, whose layers these would be", layers.WhyNot);
        Assert.False(layers.Rename(8, "Player"));
        Assert.Equal(0, engine.Posted);

        layers.Open(_game);
        Assert.Equal(1, engine.Posted);
        Assert.Null(layers.WhyNot);
        Assert.Equal([(0, "Default")], layers.Named);
        Assert.Equal("Layers.Default", layers.CodeNameOf(0));
        Assert.False(File.Exists(LayerSettings.FileIn(_game)));
        layers.Open(_game);
        Assert.Equal(1, engine.Posted);

        Assert.True(layers.Rename(8, " Player "));
        Assert.Equal(2, engine.Posted);
        Assert.Equal("Player", LayerSettings.Read(_game).NameOf(8));
        Assert.Equal("Player", world.Layers.NameOf(8));
        Assert.Equal(("Layers.Player", (string?)null), (layers.CodeNameOf(8), layers.CodeNameOf(9)));
        Assert.Equal([(0, "Default"), (8, "Player")], layers.Named);

        Assert.True(layers.Rename(9, "player bullets"));
        Assert.Equal("Layers.PlayerBullets", layers.CodeNameOf(9));

        // Refused, and nothing written or told: a name taken whatever its case, Default, the same name again.
        int posted = engine.Posted;
        Assert.Contains("Layer 8 is called Player", layers.WhyNotNamed(10, "PLAYER"), StringComparison.Ordinal);
        Assert.False(layers.Rename(10, "PLAYER"));
        Assert.NotNull(layers.WhyNotNamed(0, "Ground"));
        Assert.False(layers.Rename(0, "Ground"));
        Assert.False(layers.Rename(8, "Player"));
        Assert.Null(layers.WhyNotNamed(8, "Hero"));
        Assert.Equal(posted, engine.Posted);
        Assert.Null(LayerSettings.Read(_game).NameOf(10));

        // Emptied, a layer has no name again, in the file and the world.
        Assert.True(layers.Rename(8, string.Empty));
        Assert.Null(LayerSettings.Read(_game).NameOf(8));
        Assert.Null(world.Layers.NameOf(8));
        Assert.Null(layers.CodeNameOf(8));

        // Another game opened is its own layers.
        string other = Path.Combine(_game, "other");
        Directory.CreateDirectory(other);
        layers.Open(other);
        Assert.Equal([(0, "Default")], layers.Named);
        Assert.Null(world.Layers.NameOf(9));
    }

    /// <summary>A file that cannot be read is left as it is: the page says why and changes nothing, and the world has Default alone.</summary>
    [Fact]
    public void AnUnreadableFileIsLeftAlone()
    {
        World world = Project();
        string file = LayerSettings.FileIn(_game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"abyssLayers": 7}""");

        var layers = new LayersViewModel(new Counting(world));
        layers.Open(_game);
        Assert.Contains("could not be read", layers.Problem, StringComparison.Ordinal);
        Assert.Equal(layers.Problem, layers.WhyNot);
        Assert.Equal(layers.Problem, layers.WhyNotNamed(8, "Player"));

        Assert.False(layers.Rename(8, "Player"));
        Assert.Null(layers.NameOf(8));
        Assert.Equal("""{"abyssLayers": 7}""", File.ReadAllText(file));
        Assert.Equal([(0, "Default")], world.Layers.Named());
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
