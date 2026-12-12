using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's campfires: a <c>.camp</c> is made into a camp prefab first - a log drawn with the file's
/// own mesh and a fire showing a slice of its sheet, an ember on it as an instance of its second
/// prefab - then the sheet, a flicker clip of its slices, the log's mesh, and the ember.
/// </summary>
[Imports(".camp", Title = "Camps")]
public sealed class CampImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        var camp = new ImportedPrefab("Camp");
        PrefabEntity log = camp.Spawn("Log");
        camp.SetMesh(log, "#Log");
        PrefabEntity fire = camp.Spawn("Fire");
        camp.Set(fire, new Transform { Translation = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One });
        camp.SetSprite(fire, "#Atlas", "Fire0");
        camp.Instance("#Ember", fire);
        context.AddPrefab("Camp", camp);

        var atlas = new ImportedImage(4, 2, new byte[4 * 2 * 4]);
        atlas.Slice("Fire0", 0, 0, 2, 2);
        atlas.Slice("Fire1", 2, 0, 2, 2);
        context.AddImage("Atlas", atlas);

        var flicker = new AnimationClipDocument { Samples = 8, Loop = true };
        flicker.Frames.Add(context.Frame(0f, "Atlas", "Fire0"));
        flicker.Frames.Add(context.Frame(0.125f, "Atlas", "Fire1"));
        flicker.Events.Add(new ClipEvent(0.125f, "Crackle", "{}"));
        context.AddClip("Flicker", flicker);

        Vector3[] quad = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)];
        context.AddMesh("Log", new ImportedMeshData(quad, [0, 1, 2, 0, 2, 3]));

        var ember = new ImportedPrefab("Ember");
        ember.SetSprite(ember.Root, "#Atlas", "Fire1");
        PrefabEntity glow = ember.Spawn("Glow");
        ember.SetMesh(glow, "#Log");
        context.AddPrefab("Ember", ember);
    }
}

/// <summary>
/// The clips and prefabs a package's or the game's importer makes of a file: kept in the file's
/// sidecar, a clip read by the world under <c>file#label</c> and a prefab built in the editor's world
/// as the import lands, shown under the file and offered where a clip and a prefab go, said in the
/// file's Inspector, and packed so a game played from its packs alone plays and instances them.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedPrefabsTests : IDisposable
{
    private const string Camp = "props/night.camp";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-prefabs-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedPrefabsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "props"));
        File.WriteAllText(Path.Combine(Assets, "props", "night.camp"), "a camp\n");
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Packed => Path.Combine(_game, "build", Pack.Main);

    public void Dispose()
    {
        AssetShelf.ImportedExtensions = new HashSet<string>();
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

    [Fact]
    public void AnImportersClipsAndPrefabsAreKeptBuiltShownAndPacked()
    {
        World world = Made(Assets);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<CampImporter>();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        world.SceneLoader.Cache = Path.Combine(_game, "cache");
        editor.Refresh();
        editor.Show();
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Camp));

        // What it made, in its sidecar.
        Assert.Equal(
            [ImportedKind.Prefab, ImportedKind.Image, ImportedKind.Clip, ImportedKind.Mesh, ImportedKind.Prefab],
            AssetDatabase.Open(Assets).MadeOf(Camp).Select(made => made.Kind));

        // The clip read by the world under file#label.
        ClipId flicker = world.LoadClip(Camp + "#Flicker");
        Until(world, () => world.StateOf(flicker) != AssetState.Loading);
        Assert.Equal("Crackle", Assert.Single(world.EventsOf(flicker)).Type);

        // The prefab built as the import landed: the camp, its log drawn with the file's mesh, its
        // fire showing a slice of the file's sheet, and the ember on it an instance of the file's own.
        SceneDocument camp = SceneFile.Read(editor.Files.Cache.ArtifactOf(editor.Project.Database.IdOf(Camp), "Camp", ImportedKind.Prefab));
        Assert.Equal(["Camp", "Log", "Fire", "Ember"], camp.Entities.Select(entity => entity.Name));
        Assert.Equal(Camp + "#Log", camp.Assets.Single(asset => asset.Name == camp.Entities[1].Mesh).Path);
        SceneAsset ember = camp.Assets.Single(asset => asset.Name == camp.Entities[3].Prefab);
        Assert.Equal((Camp + "#Ember", AssetGuid.OfPart(editor.Project.Database.IdOf(Camp), "Ember")), (ember.Path, ember.Guid));
        Assert.Contains(Camp + "#Atlas", SceneJson.ToJson(camp), StringComparison.Ordinal);

        // A scene makes an instance of it by the file's own path, which stands for its first, as of a
        // model: the camp, built whole, the ember's sprite in it.
        int before = world.EntityCount;
        PrefabId built = world.LoadPrefab(Camp);
        Until(world, () => world.StateOf(built) != AssetState.Loading, step: () => world.SceneLoader.Step());
        Assert.Equal(AssetState.Loaded, world.StateOf(built));
        ulong made = world.Instantiate(built, Vector3.Zero, Quaternion.Identity);
        Until(world, () => world.EntityCount >= before + 4, step: () => world.SceneLoader.Step());
        Assert.Equal("Camp", world.EntityName(made));
        Assert.NotNull(world.MeshOf(Glow(world, made)));

        // Shown under the file, offered where a clip and a prefab go, said in its Inspector.
        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.AssetPath == Camp);
        IReadOnlyList<ProjectItemViewModel> parts = editor.Project.ImportedOf(entry);
        Assert.Equal(["Camp", "Atlas", "Fire0", "Fire1", "Flicker", "Log", "Ember"], parts.Select(part => part.Name));
        ImportedPartViewModel shownCamp = parts.OfType<ImportedPartViewModel>().First();
        Assert.Equal(4, shownCamp.Entities);
        Assert.Equal(2, parts.OfType<ImportedPartViewModel>().Single(part => part.Kind == ImportedKind.Clip).Clip?.Frames.Count);
        Assert.Equal([Camp + "#Camp", Camp + "#Ember"], editor.Project.ImportedPrefabParts);
        Assert.Equal([Camp + "#Flicker"], editor.Project.ImportedClipParts);
        Assert.True(editor.Project.MadeAPrefabFirst(Camp));
        Assert.Contains(editor.Animator.Clips, choice => choice.Path == Camp + "#Flicker" && choice.Model == editor.Project.Database.IdOf(Camp));
        editor.Project.OpenFolder(editor.Project.FolderAt(entry.Path[..entry.Path.LastIndexOf('/')])!);
        editor.Project.Picked = editor.Project.Entries.Single(each => each.Path == entry.Path);
        editor.Show();
        ImportedFileViewModel inspected = Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
        Assert.Equal((4, 2), (inspected.EntitiesOf("Camp"), inspected.EntitiesOf("Ember")));
        Assert.True(inspected.ClipOf("Flicker")?.Loop);

        // Packed with the file, each under its name, the file's own path standing for its first, and
        // played and instanced the same by a game whose folder holds nothing.
        Assert.True(editor.Project.Database.SetAddress(Camp, new AssetAddress("props/night")));
        editor.Show();
        editor.Pack.Start(Packed);
        editor.Textures.Finish();
        editor.Show();
        editor.Pack.Finish();
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Prefab, pack.Find(Camp + "#Camp").Kind);
            Assert.Equal(PackEntryKind.Prefab, pack.Find(Camp + "#Ember").Kind);
            Assert.Equal(PackEntryKind.AnimationClip, pack.Find(Camp + "#Flicker").Kind);
            Assert.Equal(PackEntryKind.Prefab, pack.Find(Camp).Kind);
            Assert.Equal(PackEntryKind.Mesh, pack.Find(Camp + "#Log").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find(Camp + "#Atlas").Kind);
        }

        World player = Made(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        ClipId played = player.LoadClip(Camp + "#Flicker");
        Until(player, () => player.StateOf(played) != AssetState.Loading);
        Assert.Equal("Crackle", Assert.Single(player.EventsOf(played)).Type);

        int had = player.EntityCount;
        PrefabId loaded = player.LoadPrefab(Camp);
        Until(player, () => player.StateOf(loaded) != AssetState.Loading, step: () => player.SceneLoader.Step());
        Assert.Equal(AssetState.Loaded, player.StateOf(loaded));
        ulong instance = player.Instantiate(loaded, Vector3.Zero, Quaternion.Identity);
        Until(player, () => player.EntityCount >= had + 4, step: () => player.SceneLoader.Step());
        Assert.Equal("Camp", player.EntityName(instance));
        Assert.NotNull(player.MeshOf(Glow(player, instance)));

        PrefabId second = player.LoadPrefab(AssetGuid.OfPart(editor.Project.Database.IdOf(Camp), "Ember"));
        Until(player, () => player.StateOf(second) != AssetState.Loading, step: () => player.SceneLoader.Step());
        Assert.Equal(AssetState.Loaded, player.StateOf(second));
    }

    /// <summary>The entity called Glow under <paramref name="root"/>: the ember's own, which an instance has only where the ember on it is built too.</summary>
    private static ulong Glow(World world, ulong root)
    {
        var open = new Stack<ulong>([root]);
        while (open.TryPop(out ulong at))
        {
            if (world.EntityName(at) == "Glow")
            {
                return at;
            }

            foreach (ulong child in world.ChildrenOf(at))
            {
                open.Push(child);
            }
        }

        Assert.Fail("the ember on the camp is built, its glow with it");
        return 0;
    }

    /// <summary>A world reading <paramref name="assets"/>, made where it is not there, let go of with the test.</summary>
    private World Made(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    private static void Until(World world, Func<bool> done, Action? step = null)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            step?.Invoke();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.True(done(), "it came to be");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
