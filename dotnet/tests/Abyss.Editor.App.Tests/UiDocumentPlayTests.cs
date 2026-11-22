using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A game's UI document in the editor, from editing through Play and Stop: a preview while the game
/// is edited, the game's as it plays, and a preview again after Stop — never in what Play keeps.
/// </summary>
public sealed class UiDocumentPlayTests : IDisposable
{
    private const string MenuPath = "ui/main menu.ui";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-play-{Guid.NewGuid():N}");

    public UiDocumentPlayTests() => Directory.CreateDirectory(Path.Combine(_root, "ui"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>What the build would write half of: a class that counts what it is told.</summary>
    private sealed class Menu : UiView
    {
        public int ShownTimes { get; private set; }

        public int HiddenTimes { get; private set; }

        protected override void Shown() => ShownTimes++;

        protected override void Hidden() => HiddenTimes++;
    }

    /// <summary>
    /// Edited, the document is shown and its class not made; Play keeps nothing of it, and says
    /// nothing of it; as the game plays its class is made and told; Stop tells it it is hidden and
    /// takes the document away, and the editor shows it again, afresh, as a preview.
    /// </summary>
    [Fact]
    public void ADocumentIsAPreviewThenTheGamesThenAPreviewAgain()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        world.Transform();
        world.GlobalTransform();
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database.IdOf(MenuPath), () => made = new Menu());

        AssetGuid id = world.SceneLoader.Database.IdOf(MenuPath);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 14,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{MenuPath}}", "guid": "{{id}}" } } } }
              ]
            }
            """));

        using var play = new PlayMode(world, [], 0, []);
        Until(world, play, () => Top(world) is not null);
        ulong preview = Top(world)!.Value;
        Assert.Null(made);

        List<string> notes = [];
        play.Play(notes);
        Assert.Empty(notes);
        Until(world, play, () => made is { ShownTimes: 1 });
        Assert.Equal(preview, made!.Root);

        Menu played = made;
        Assert.NotNull(play.Stop());
        Assert.Equal(1, played.HiddenTimes);
        Until(world, play, () => Top(world) is { } again && again != preview);
        Assert.Same(played, made);
    }

    /// <summary>Frames as the editor has them, until <paramref name="done"/>.</summary>
    private static void Until(World world, PlayMode play, Func<bool> done)
    {
        for (int frame = 0; frame < 2_000 && !done(); frame++)
        {
            world.SceneLoader.Step();
            Assert.True(world.RunBevyFrame());
            play.Frame(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>The top of the document, named Screen, where it is in the world.</summary>
    private static ulong? Top(World world)
    {
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int listed = world.Entities(0, rows, out _);
        return rows.Take(listed).Select(row => (ulong?)row.Id).FirstOrDefault(entity => world.EntityName(entity!.Value) == "Screen");
    }
}
