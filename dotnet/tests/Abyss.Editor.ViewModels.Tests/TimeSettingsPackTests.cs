using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A game's clock in a pack a build makes: carried where the game says one, which a game playing from it uses.</summary>
public sealed class TimeSettingsPackTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-time-pack-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TimeSettingsPackTests()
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

    /// <summary>
    /// A game with no <c>time.json</c> packs none, and plays at sixty steps a second; one with a file
    /// packs it, and plays by it; one whose file cannot be read packs none, and the build says why.
    /// </summary>
    [Fact]
    public void APackCarriesTheGamesClock()
    {
        string assets = Path.Combine(_game, "assets");
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);

        string bare = Path.Combine(_game, "bare", Pack.Main);
        Built(editor, bare);
        using (Pack pack = Pack.Open(bare))
        {
            Assert.Equal(PackEntryKind.None, pack.Find(TimeSettings.PathName).Kind);
        }

        var slow = new TimeSettings { FixedTimestep = 0.02, TimeScale = 0.5 };
        slow.Write(_game);
        string packed = Path.Combine(_game, "build", Pack.Main);
        Built(editor, packed);
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find(TimeSettings.PathName).Kind);
        }

        TimeSettings played = Player.Plan(Path.Combine(_game, "build"), []).Time;
        Assert.Equal(slow.ToJson(), played.ToJson());

        File.WriteAllText(TimeSettings.FileIn(_game), "{}");
        string broken = Path.Combine(_game, "broken", Pack.Main);
        Built(editor, broken);
        using (Pack pack = Pack.Open(broken))
        {
            Assert.Equal(PackEntryKind.None, pack.Find(TimeSettings.PathName).Kind);
        }

        Assert.Contains(editor.Pack.Last!.Notes, note => note.StartsWith("settings/time.json could not be read, so a game playing from the pack takes sixty fixed steps a second", StringComparison.Ordinal));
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

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
