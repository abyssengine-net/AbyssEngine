using System.Text;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's sorting layers - kept in <c>settings/sorting.json</c> and in its pack - changed as
/// Project Settings changes them, found from code by a layer's name, and what the engine's player
/// makes of them.
/// </summary>
public sealed class SortingLayersTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-sorting-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SortingLayersTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Ready()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        return world;
    }

    private static string Names(SortingLayers layers) => string.Join(", ", layers.Layers.Select(layer => layer.Name));

    /// <summary>Default, Background, Characters and Foreground, on Y.</summary>
    private static SortingLayers Level()
    {
        var layers = new SortingLayers { Axis = SortAxis.Y };
        layers.Rename(layers.Add().Id, "Background");
        layers.Rename(layers.Add().Id, "Characters");
        layers.Rename(layers.Add().Id, "Foreground");
        return layers;
    }

    /// <summary>
    /// A game with no file has Default alone, on Z; a list is written where a game keeps it and read
    /// back as it was, its axis with it, and its text is what the engine reads.
    /// </summary>
    [Fact]
    public void TheLayersAreKeptInTheGamesSettings()
    {
        Assert.Equal("settings/sorting.json", SortingLayers.PathName);
        Assert.Equal(Path.Combine(_root, "settings", "sorting.json"), SortingLayers.FileIn(_root));

        SortingLayers none = SortingLayers.Read(_root);
        Assert.Equal(("Default", SortAxis.Z), (Names(none), none.Axis));
        Assert.Equal(SortingLayers.Default, none.Layers[0].Id);

        Level().Write(_root);
        SortingLayers read = SortingLayers.Read(_root);
        Assert.Equal(("Default, Background, Characters, Foreground", SortAxis.Y), (Names(read), read.Axis));
        Assert.Equal(Level().Layers, read.Layers);
        Assert.Equal(Level().ToJson(), read.ToJson());
        Assert.Contains("\"axis\": \"Y\"", read.ToJson(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A layer added is New Layer, numbered after the one before; renamed, trimmed, numbered where the
    /// name is taken, and left as it was for nothing but spaces; Default is never renamed, moved or
    /// taken away; a layer moves anywhere after Default; and an identity is never given twice.
    /// </summary>
    [Fact]
    public void LayersAreAddedRenamedMovedAndTakenAway()
    {
        var layers = new SortingLayers();
        SortingLayer first = layers.Add();
        SortingLayer second = layers.Add();
        Assert.Equal(("New Layer", "New Layer 2"), (first.Name, second.Name));
        Assert.Equal([0u, 1, 2], layers.Layers.Select(layer => layer.Id));

        Assert.Equal("Front", layers.Rename(first.Id, "  Front "));
        Assert.Equal("Front 2", layers.Rename(second.Id, "Front"));
        Assert.Equal("Front 2", layers.Rename(second.Id, "   "));
        Assert.Equal("Default", layers.Rename(SortingLayers.Default, "Ground"));
        Assert.Null(layers.Rename(99, "Nowhere"));
        Assert.Same(layers.Find(first.Id), layers.Named("Front"));
        Assert.Null(layers.Named("front"));

        Assert.True(layers.Move(second.Id, 1));
        Assert.Equal("Default, Front 2, Front", Names(layers));
        Assert.False(layers.Move(second.Id, 0), "never above Default");
        Assert.False(layers.Move(SortingLayers.Default, 2), "never Default");
        Assert.False(layers.Move(second.Id, 3), "nowhere past the end");
        Assert.False(layers.Move(second.Id, 1), "where it is");
        Assert.False(layers.Move(42, 1));

        Assert.False(layers.Remove(SortingLayers.Default));
        Assert.True(layers.Remove(second.Id));
        Assert.False(layers.Remove(second.Id));
        Assert.Equal(3u, layers.Add().Id);

        // The next identity is kept in the file, so one taken away last is not given again.
        Assert.True(layers.Remove(3));
        SortingLayers read = SortingLayers.Parse(layers.ToJson());
        Assert.Equal(4u, read.Add().Id);

        SortingLayers copy = layers.Copy();
        copy.Add();
        Assert.NotEqual(copy.Layers.Count, layers.Layers.Count);
    }

    /// <summary>
    /// Text that is not a list is refused, saying why: no version or a newer one, no layers, Default
    /// not first, two of one identity or one name, one with no name, an axis neither Z nor Y, or no JSON.
    /// </summary>
    [Theory]
    [InlineData("""{"layers": [{"id": 0, "name": "Default"}]}""", "which version")]
    [InlineData("""{"abyssSorting": 2, "layers": [{"id": 0, "name": "Default"}]}""", "version 2")]
    [InlineData("""{"abyssSorting": 1}""", "no layers")]
    [InlineData("""{"abyssSorting": 1, "layers": [{"id": 3, "name": "Default"}]}""", "not Default")]
    [InlineData("""{"abyssSorting": 1, "layers": [{"id": 0, "name": "Default"}, {"id": 0, "name": "A"}]}""", "two layers are 0")]
    [InlineData("""{"abyssSorting": 1, "layers": [{"id": 0, "name": "Default"}, {"id": 1, "name": "Default"}]}""", "two layers are called Default")]
    [InlineData("""{"abyssSorting": 1, "layers": [{"id": 0, "name": "Default"}, {"id": 1, "name": " "}]}""", "has no name")]
    [InlineData("""{"abyssSorting": 1, "layers": [{"id": 0, "name": "Default"}], "axis": "X"}""", "X is no axis")]
    [InlineData("not json", "not a list")]
    public void WhatIsNotAListIsRefusedSayingWhy(string json, string why)
    {
        FormatException refused = Assert.Throws<FormatException>(() => SortingLayers.Parse(json));
        Assert.Contains(why, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A world takes the list as the editor and a game tell it, and finds a layer by its name, matched
    /// as it is written.
    /// </summary>
    [Fact]
    public void AWorldFindsALayerByItsName()
    {
        World world = Ready();
        Assert.Equal(0u, world.SortingLayerNamed("Default"));
        Assert.Null(world.SortingLayerNamed("Characters"));

        SortingLayers level = Level();
        world.UseSortingLayers(level);
        Assert.Equal(level.Named("Characters")!.Id, world.SortingLayerNamed("Characters"));
        Assert.Null(world.SortingLayerNamed("characters"));
    }

    /// <summary>A sprite's order names its layer by a number the inspector shows as a list of the layers: the engine says so of its field.</summary>
    [Fact]
    public void ASpritesLayerIsANumberThatNamesALayer()
    {
        World world = Ready();
        FieldHint layer = Assert.Single(world.HintsOf(world.LayoutOf("SortingOrder").Id), hint => hint.SortingLayer);
        Assert.Equal("layer", layer.Field);
        Assert.False(layer.Bus);
    }

    /// <summary>
    /// A game plays with the layers its pack holds, or its folders; one with none has Default alone,
    /// and one that cannot be read has Default alone and says why, as it starts.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheLayersItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Equal("Default", Names(Player.Plan(home, []).Sorting));

        Level().Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("Default, Background, Characters, Foreground", (string?)null), (Names(folders.Sorting), folders.SortingProblem));
        Assert.Equal(SortAxis.Y, folders.Sorting.Axis);

        string beside = Path.Combine(home, Pack.Main);
        var packed = new SortingLayers();
        packed.Rename(packed.Add().Id, "Packed");
        Packed(beside, packed.ToJson());
        Assert.Equal("Default, Packed", Names(Player.Plan(home, []).Sorting));

        string old = Path.Combine(_root, "old.abypack");
        Packed(old, null);
        Assert.Equal("Default", Names(Player.Plan(home, ["--pack", old]).Sorting));

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, """{"abyssSorting": 1, "layers": []}""");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Equal("Default", Names(refused.Sorting));
        Assert.Contains("not Default", refused.SortingProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(SortingLayers.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.Equal("Default", Names(unread.Sorting));
        Assert.NotNull(unread.SortingProblem);

        // As the game starts, its world sorts by those layers, and ones that could not be read are said.
        World world = Ready();
        Player.UseSorting(world, folders);
        Assert.NotNull(world.SortingLayerNamed("Foreground"));
        LogReader reader = LogReader.FromNow();
        Player.UseSorting(world, unread);
        Assert.Null(world.SortingLayerNamed("Foreground"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/sorting.json could not be read, so every sprite is drawn on Default: ", StringComparison.Ordinal));
    }

    /// <summary>A pack holding the build's settings and, unless there are none, sorting layers.</summary>
    private static void Packed(string path, string? layers)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        if (layers is not null)
        {
            writer.Add(AssetGuid.None, 4, PackEntryKind.Settings, SortingLayers.PathName, Encoding.UTF8.GetBytes(layers));
        }

        writer.Finish();
    }
}
