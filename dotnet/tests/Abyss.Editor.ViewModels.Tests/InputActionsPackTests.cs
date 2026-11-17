using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A game's input actions in a pack a build makes: carried where the game has them, which a game playing from it uses.</summary>
public sealed class InputActionsPackTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-input-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public InputActionsPackTests()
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

    /// <summary>A game with no <c>input.json</c> packs none, and plays with the default actions; one with a file packs it, and plays with its own.</summary>
    [Fact]
    public void APackCarriesTheGamesInputActions()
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
            Assert.Equal(PackEntryKind.None, pack.Find(InputActions.PathName).Kind);
        }

        var flying = new InputActions();
        flying.AddMap("Flying").Add("Climb", ActionType.Axis, Bind.Keys(Key.S, Key.W));
        flying.Write(_game);
        string packed = Path.Combine(_game, "build", Pack.Main);
        Built(editor, packed);
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find(InputActions.PathName).Kind);
        }

        InputActions played = Player.Plan(Path.Combine(_game, "build"), []).Input;
        Assert.Equal(flying.ToJson(), played.ToJson());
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
