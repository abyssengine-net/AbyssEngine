using System.Text.Json;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// The keys the build writes for a game's addressable assets: each found by its identity, wherever
/// its file is and whatever its address is now, then by its address, the piece after <c>#</c> kept;
/// and a model's clips named in its sidecar, which the build names their keys by, kept through every
/// other change to it.
/// </summary>
public sealed class AssetKeyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-asset-keys-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AssetKeyTests() => Directory.CreateDirectory(_root);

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
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    private string Write(string relative, string contents = "x")
    {
        string full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
        return full;
    }

    private string SidecarText(string relative) => File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, relative)));

    private World Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        return world;
    }

    /// <summary>A key says its address, and the identity it was given; none where it was given none, and no address is refused.</summary>
    [Fact]
    public void AKeyIsItsAddressAndItsIdentity()
    {
        var fox = new PrefabAddress("fox", "fba788ef5f244de79da49a4380a06761");
        Assert.Equal("fox", fox.Address);
        Assert.Equal("fox", fox.ToString());
        Assert.Equal(AssetGuid.Parse("fba788ef5f244de79da49a4380a06761"), fox.Id);
        Assert.False(new ClipAddress("fox#Walk").Id.Known);
        Assert.Throws<ArgumentException>(() => new SceneAddress(""));
        Assert.Equal("Animals", new LabelName("Animals").ToString());
        Assert.Throws<ArgumentException>(() => new LabelName(""));
    }

    /// <summary>
    /// A key is made again from the identity a game saved of it, of each kind, a clip's with its name
    /// after the model's; a key is made from no identity of none.
    /// </summary>
    [Fact]
    public void AKeyIsMadeFromASavedIdentity()
    {
        Write("models/fox.glb");
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("models/fox.glb");
        World world = Game();

        AssetKey[] made =
        [
            PrefabAddress.FromId(id), MaterialAddress.FromId(id), ImageAddress.FromId(id), AudioAddress.FromId(id),
            SceneAddress.FromId(id), ShaderAddress.FromId(id), ClipAddress.FromId(id),
        ];
        Assert.All(made, key =>
        {
            Assert.Equal(id, key.Id);
            Assert.Equal(id.ToString(), key.Address);
            Assert.Equal("models/fox.glb", world.PathOf(key));
        });

        ClipAddress walk = ClipAddress.FromId(id, "Walk");
        Assert.Equal(id, walk.Id);
        Assert.Equal($"{id}#Walk", walk.Address);
        Assert.Equal("models/fox.glb#Walk", world.PathOf(walk));

        Assert.Throws<ArgumentException>(() => PrefabAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => MaterialAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => ImageAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => AudioAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => SceneAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => ShaderAddress.FromId(AssetGuid.None));
        Assert.Throws<ArgumentException>(() => ClipAddress.FromId(AssetGuid.None, "Walk"));

        MeshAddress body = MeshAddress.FromId(id, "Mesh1/Primitive0");
        Assert.Equal((id, $"{id}#Mesh1/Primitive0"), (body.Id, body.Address));
        Assert.Equal("models/fox.glb#Mesh1/Primitive0", world.PathOf(body));
        Assert.Throws<ArgumentException>(() => MeshAddress.FromId(AssetGuid.None, "Mesh0/Primitive0"));
        Assert.Throws<ArgumentException>(() => MeshAddress.FromId(id, ""));
    }

    /// <summary>A build's scene is opened by its key: its identity where it has moved since, its path where it has none.</summary>
    [Fact]
    public void ABuildsSceneIsOpenedByItsKey()
    {
        Write("levels/one.scene", """{ "abyssScene": 1, "entities": [] }""");
        AssetGuid id = AssetDatabase.Open(_root).IdOf("levels/one.scene");
        World world = Game();

        SceneAddress moved = new BuildScene("scenes/where it was.scene", id).Key;
        Assert.Equal((id, "scenes/where it was.scene"), (moved.Id, moved.Address));
        Assert.Equal("levels/one.scene", world.PathOf(moved));

        SceneAddress named = new BuildScene("levels/one.scene", AssetGuid.None).Key;
        Assert.False(named.Id.Known);
        Assert.Equal("levels/one.scene", world.PathOf(named));
    }

    /// <summary>
    /// A key finds its file by its identity, though its address is not the file's any more, the
    /// piece after <c>#</c> kept; with no identity, or one no file has, by its address, as a string
    /// is found.
    /// </summary>
    [Fact]
    public void AKeyFindsItsFileByItsIdentityThenItsAddress()
    {
        Write("models/fox.glb");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAddress("models/fox.glb", new AssetAddress("fox")));
        string id = database.IdOf("models/fox.glb").ToString();
        World world = Game();

        Assert.Equal("models/fox.glb", world.PathOf(new PrefabAddress("an address it had once", id)));
        Assert.Equal("models/fox.glb#Walk", world.PathOf(new ClipAddress("an address it had once#Walk", id)));
        Assert.Equal("models/fox.glb", world.PathOf(new PrefabAddress("fox")));
        Assert.Equal("models/fox.glb#Walk", world.PathOf(new ClipAddress("fox#Walk", "00000000000000000000000000000001")));

        // Moved, and found where it is now.
        Directory.CreateDirectory(Path.Combine(_root, "animals"));
        File.Move(Path.Combine(_root, "models", "fox.glb"), Path.Combine(_root, "animals", "fox.glb"));
        File.Move(Path.Combine(_root, "models", "fox.glb.abyss"), Path.Combine(_root, "animals", "fox.glb.abyss"));
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        Assert.Equal("animals/fox.glb#Run", world.PathOf(new ClipAddress("fox#Run", id)));
    }

    /// <summary>A scene loaded by its key is the file of its identity, its address an old one.</summary>
    [Fact]
    public void ASceneIsLoadedByItsKey()
    {
        Write("levels/one.scene", """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Floor", "components": {} } ] }""");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAddress("levels/one.scene", new AssetAddress("level one")));
        string id = database.IdOf("levels/one.scene").ToString();
        World world = Game();

        SceneId scene = new SceneAccess(world).Load(new SceneAddress("the first level", id), SceneMode.Additive);
        for (int step = 0; step < 500 && world.SceneLoader.StateOf(scene) == SceneState.Loading; step++)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        Assert.Equal("levels/one.scene", world.ScenePath(scene));

        // And by the loader itself, as a flow reaches it.
        SceneId again = world.SceneLoader.Load(new SceneAddress("the first level", id), SceneMode.Additive);
        for (int step = 0; step < 500 && world.SceneLoader.StateOf(again) == SceneState.Loading; step++)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
        }

        Assert.Equal("levels/one.scene", world.ScenePath(again));
    }

    /// <summary>
    /// Each of the world's loads given a key loads the file of the key's identity, its address an old
    /// one: what the same load gives for that file's path.
    /// </summary>
    [Fact]
    public void EachLoadByKeyLoadsTheFileOfItsIdentity()
    {
        string[] files = ["prefabs/enemy.prefab", "textures/stone.png", "materials/stone.mat", "clips/coin.anim", "audio/hit.wav"];
        foreach (string file in files)
        {
            Write(file, file.EndsWith(".mat", StringComparison.Ordinal) ? """{ "abyssMaterial": 1 }""" : "x");
        }

        AssetDatabase database = AssetDatabase.Open(_root);
        string Id(string path) => database.IdOf(path).ToString();
        World world = Game();

        Assert.Equal(world.LoadPrefab("prefabs/enemy.prefab"), world.LoadPrefab(new PrefabAddress("stale", Id("prefabs/enemy.prefab"))));
        Assert.Equal(world.LoadImage("textures/stone.png"), world.LoadImage(new ImageAddress("stale", Id("textures/stone.png"))));
        Assert.Equal(world.LoadCubemap("textures/stone.png"), world.LoadCubemap(new ImageAddress("stale", Id("textures/stone.png"))));
        Assert.Equal(world.LoadMaterial("materials/stone.mat"), world.LoadMaterial(new MaterialAddress("stale", Id("materials/stone.mat"))));
        Assert.Equal(world.LoadClip("clips/coin.anim"), world.LoadClip(new ClipAddress("stale", Id("clips/coin.anim"))));
        Assert.Equal(world.LoadAudioClip("audio/hit.wav"), world.LoadAudioClip(new AudioAddress("stale", Id("audio/hit.wav"))));

        var access = new AssetAccess(world);
        Assert.Equal(world.LoadPrefab("prefabs/enemy.prefab"), access.LoadPrefab(new PrefabAddress("stale", Id("prefabs/enemy.prefab"))));
        Assert.Equal(world.LoadImage("textures/stone.png"), access.LoadImage(new ImageAddress("stale", Id("textures/stone.png"))));
        Assert.Equal(world.LoadCubemap("textures/stone.png"), access.LoadCubemap(new ImageAddress("stale", Id("textures/stone.png"))));
        Assert.Equal(world.LoadMaterial("materials/stone.mat"), access.LoadMaterial(new MaterialAddress("stale", Id("materials/stone.mat"))));
        Assert.Equal(world.LoadClip("clips/coin.anim"), access.LoadClip(new ClipAddress("stale", Id("clips/coin.anim"))));
        Assert.Equal(world.LoadAudioClip("audio/hit.wav"), access.LoadAudioClip(new AudioAddress("stale", Id("audio/hit.wav"))));
    }

    /// <summary>A mesh's key loads its part of the model of its identity, the model's address an old one, as the same load by its path does; by its address where the identity is none.</summary>
    [Fact]
    public void AMeshIsLoadedByItsKey()
    {
        Write("models/door.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAddress("models/door.gltf", new AssetAddress("door")));
        AssetGuid id = database.IdOf("models/door.gltf");
        World world = Game();
        MeshId frame = world.LoadMesh("models/door.gltf#Mesh0/Primitive0");

        Assert.Equal(frame, world.LoadMesh(new MeshAddress("an address it had once#Mesh0/Primitive0", id.ToString())));
        Assert.Equal(frame, world.LoadMesh(new MeshAddress("door#Mesh0/Primitive0")));
        Assert.Equal(frame, new AssetAccess(world).LoadMesh(MeshAddress.FromId(id, "Mesh0/Primitive0")));
        Assert.NotEqual(frame, world.LoadMesh(new MeshAddress("door#Mesh1/Primitive0", id.ToString())));
        Assert.Throws<ArgumentNullException>(() => world.LoadMesh((MeshAddress)null!));
    }

    /// <summary>A label's name loads what carries the label, as the label as a string does.</summary>
    [Fact]
    public void ALabelsNameLoadsWhatCarriesIt()
    {
        Write("prefabs/enemy.prefab", """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Enemy", "components": {} } ] }""");
        Assert.True(AssetDatabase.Open(_root).SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["Enemies"])));
        World world = Game();
        var access = new AssetAccess(world);
        Assert.Equal([world.LoadPrefab("prefabs/enemy.prefab")], access.LoadPrefabs(new LabelName("Enemies")));
        Assert.Equal([world.LoadPrefab("prefabs/enemy.prefab")], world.LoadPrefabs(new LabelName("Enemies")));
        Assert.Empty(access.LoadPrefabs(new LabelName("Nothing carries this")));
        Assert.Throws<ArgumentNullException>(() => access.LoadPrefabs((LabelName)null!));
    }

    /// <summary>
    /// A model's clips are named in its sidecar, read back as it is opened again, and kept as its
    /// address, its settings and a copy of it are written; named again as they are, it is not
    /// written again, and with none, the list is gone.
    /// </summary>
    [Fact]
    public void AModelsClipNamesAreKeptInItsSidecar()
    {
        Write("models/fox.glb");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Empty(database.ClipNamesOf("models/fox.glb"));
        Assert.True(database.SetClipNames("models/fox.glb", ["Run", "Survey", "Walk"]));
        using (JsonDocument read = JsonDocument.Parse(SidecarText("models/fox.glb")))
        {
            Assert.Equal(["Run", "Survey", "Walk"], read.RootElement.GetProperty("clips").EnumerateArray().Select(clip => clip.GetString()));
        }

        Assert.Equal(["Run", "Survey", "Walk"], AssetDatabase.Open(_root).ClipNamesOf("models/fox.glb#Run"));

        Assert.True(database.SetAddress("models/fox.glb", new AssetAddress("fox", ["Animals"])));
        Assert.Contains("\"clips\"", SidecarText("models/fox.glb"), StringComparison.Ordinal);
        Assert.True(database.Set("models/fox.glb", ImportSettings.NothingSaid with { Scale = ImportSettings.ScaleOf(0.01f) }));
        Assert.Contains("\"clips\"", SidecarText("models/fox.glb"), StringComparison.Ordinal);
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "models", "fox.glb"), Write("models/fox copy.glb")));
        Assert.Equal(["Run", "Survey", "Walk"], AssetDatabase.Open(_root).ClipNamesOf("models/fox copy.glb"));

        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "models", "fox.glb"));
        File.SetLastWriteTimeUtc(sidecar, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.True(database.SetClipNames("models/fox.glb", ["Run", "Survey", "Walk"]));
        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(sidecar));

        Assert.True(database.SetClipNames("models/fox.glb", []));
        Assert.DoesNotContain("\"clips\"", SidecarText("models/fox.glb"), StringComparison.Ordinal);
        Assert.Contains("\"address\"", SidecarText("models/fox.glb"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A model's meshes' parts are named in its sidecar beside its clips - a mesh named nothing and the
    /// default material said by leaving them out - read back as it is opened again, and kept as its
    /// clips, its address, its settings and a copy of it are written; named again as they are, it is
    /// not written again, and with none, the list is gone.
    /// </summary>
    [Fact]
    public void AModelsMeshPartsAreKeptInItsSidecar()
    {
        Write("models/door.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);
        MeshPartName[] parts = [new("Mesh0/Primitive0", "Frame", "Stone"), new("Mesh1/Primitive0", "", null), new("Mesh1/Primitive1", "", "Wood")];
        Assert.Empty(database.MeshPartsOf("models/door.gltf"));
        Assert.True(database.SetModelNames("models/door.gltf", ["Open"], parts, []));
        using (JsonDocument read = JsonDocument.Parse(SidecarText("models/door.gltf")))
        {
            JsonElement[] written = [.. read.RootElement.GetProperty("meshes").EnumerateArray()];
            Assert.Equal(["Mesh0/Primitive0", "Mesh1/Primitive0", "Mesh1/Primitive1"], written.Select(part => part.GetProperty("label").GetString()));
            Assert.False(written[1].TryGetProperty("mesh", out _));
            Assert.False(written[1].TryGetProperty("material", out _));
        }

        Assert.Equal(parts, AssetDatabase.Open(_root).MeshPartsOf("models/door.gltf#Mesh0/Primitive0"));
        Assert.Equal(["Open"], AssetDatabase.Open(_root).ClipNamesOf("models/door.gltf"));

        Assert.True(database.SetClipNames("models/door.gltf", ["Open", "Close"]));
        Assert.True(database.SetAddress("models/door.gltf", new AssetAddress("door")));
        Assert.True(database.Set("models/door.gltf", ImportSettings.NothingSaid with { Scale = ImportSettings.ScaleOf(0.01f) }));
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "models", "door.gltf"), Write("models/door copy.gltf")));
        Assert.Equal(parts, AssetDatabase.Open(_root).MeshPartsOf("models/door.gltf"));
        Assert.Equal(parts, AssetDatabase.Open(_root).MeshPartsOf("models/door copy.gltf"));

        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "models", "door.gltf"));
        File.SetLastWriteTimeUtc(sidecar, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.True(database.SetModelNames("models/door.gltf", ["Open", "Close"], [.. parts], []));
        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(sidecar));

        Assert.True(database.SetModelNames("models/door.gltf", ["Open", "Close"], [], []));
        Assert.DoesNotContain("\"meshes\"", SidecarText("models/door.gltf"), StringComparison.Ordinal);
        Assert.Contains("\"clips\"", SidecarText("models/door.gltf"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A model's materials are named in its sidecar beside its clips and meshes, one named nothing by
    /// its label alone, read back as it is opened again and kept as its clips are written; with none,
    /// the list is gone. Named as its import describes them.
    /// </summary>
    [Fact]
    public void AModelsMaterialsAreKeptInItsSidecar()
    {
        Write("models/door.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);
        MaterialSlotName[] slots = [new("Material0", "Stone"), new("Material1", null)];
        Assert.Empty(database.MaterialSlotsOf("models/door.gltf"));
        Assert.True(database.SetModelNames("models/door.gltf", [], [], slots));
        using (JsonDocument read = JsonDocument.Parse(SidecarText("models/door.gltf")))
        {
            JsonElement[] written = [.. read.RootElement.GetProperty("materials").EnumerateArray()];
            Assert.Equal(["Material0", "Material1"], written.Select(slot => slot.GetProperty("label").GetString()));
            Assert.Equal("Stone", written[0].GetProperty("name").GetString());
            Assert.False(written[1].TryGetProperty("name", out _));
        }

        Assert.Equal(slots, AssetDatabase.Open(_root).MaterialSlotsOf("models/door.gltf#Material0"));
        Assert.True(database.SetClipNames("models/door.gltf", ["Open"]));
        Assert.Equal(slots, AssetDatabase.Open(_root).MaterialSlotsOf("models/door.gltf"));
        Assert.True(database.SetModelNames("models/door.gltf", ["Open"], [], []));
        Assert.DoesNotContain("\"materials\"", SidecarText("models/door.gltf"), StringComparison.Ordinal);

        var surface = new SceneMaterial();
        var described = new ModelDescription(null, [], [], [], [new("Stone", "Material0", surface, null, null, null, null, null), new(null, "Material1", surface, null, null, null, null, null)], []);
        Assert.Equal(slots, MaterialSlotName.Of(described));
    }

    /// <summary>
    /// A video's sound tracks are kept in its sidecar, each by its name, its language and whether it plays by default,
    /// read back as it is opened again and kept as its address is written; written again as they are, the sidecar is
    /// not written again, and with none, the list is gone. Its key is a video's, named by its address as any other is.
    /// </summary>
    [Fact]
    public void AVideosSoundTracksAreKeptInItsSidecar()
    {
        Write("cutscenes/intro.mp4");
        AssetDatabase database = AssetDatabase.Open(_root);
        VideoTrackName[] tracks = [new("Music", "und", true), new(string.Empty, "deu", false)];
        Assert.Empty(database.VideoTracksOf("cutscenes/intro.mp4"));
        Assert.True(database.SetVideoTracks("cutscenes/intro.mp4", tracks));
        using (JsonDocument read = JsonDocument.Parse(SidecarText("cutscenes/intro.mp4")))
        {
            JsonElement[] written = [.. read.RootElement.GetProperty("tracks").EnumerateArray()];
            Assert.Equal(["Music", string.Empty], written.Select(track => track.GetProperty("name").GetString()));
            Assert.Equal([true, false], written.Select(track => track.GetProperty("default").GetBoolean()));
        }

        Assert.Equal(tracks, AssetDatabase.Open(_root).VideoTracksOf("cutscenes/intro.mp4"));
        Assert.True(database.SetAddress("cutscenes/intro.mp4", new AssetAddress("cutscenes/intro.mp4")));
        Assert.Equal(tracks, AssetDatabase.Open(_root).VideoTracksOf("cutscenes/intro.mp4"));
        Assert.Equal("Addresses.Cutscenes.Intro", database.KeyOf("cutscenes/intro.mp4"));

        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "cutscenes", "intro.mp4"));
        File.SetLastWriteTimeUtc(sidecar, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.True(database.SetVideoTracks("cutscenes/intro.mp4", [.. tracks]));
        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(sidecar));

        Assert.True(database.SetVideoTracks("cutscenes/intro.mp4", []));
        Assert.DoesNotContain("\"tracks\"", SidecarText("cutscenes/intro.mp4"), StringComparison.Ordinal);
        Assert.Contains("\"address\"", SidecarText("cutscenes/intro.mp4"), StringComparison.Ordinal);

        var described = new VideoDescription(2.5, 0, 0, [new VideoTrack("Music", "und", 2, 48_000, true, 1f, false)]);
        Assert.Equal([new VideoTrackName("Music", "und", true)], VideoTrackName.Of(described));
    }

    /// <summary>A video is known by the same extensions everywhere: as a file the editor lists, and as a key the build writes.</summary>
    [Fact]
    public void AVideosExtensionsAreTheKeysToo()
    {
        Assert.Equal(VideoFiles.Extensions, AddressCodeNames.Videos);
    }

    /// <summary>
    /// A model's material's key loads what the model's prefab draws it as: the material file its
    /// Materials section gives it, by its name or, named nothing, by its label, found where it is now;
    /// and the model's own where it gives none.
    /// </summary>
    [Fact]
    public void AModelsMaterialIsLoadedByItsKeyAsItsPrefabDrawsIt()
    {
        Write("models/door.gltf");
        Write("materials/painted.mat", MaterialFiles.New);
        Write("materials/plain.mat", MaterialFiles.New);
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid door = database.IdOf("models/door.gltf");
        Assert.True(database.SetModelNames("models/door.gltf", [], [], [new("Material0", "Stone"), new("Material1", null), new("Material2", "Wood")]));
        MaterialRemap remap = MaterialRemap.None
            .With("Stone", new RemappedMaterial(database.IdOf("materials/painted.mat"), "materials/where it was.mat"))
            .With("Material1", new RemappedMaterial(database.IdOf("materials/plain.mat"), "materials/plain.mat"));
        Assert.True(database.Set("models/door.gltf", ImportSettings.NothingSaid, ClipSettings.Default, remap));
        World world = Game();

        Assert.Equal(world.LoadMaterial("materials/painted.mat"), world.LoadMaterial(new MaterialAddress("door#Material0", door.ToString())));
        Assert.Equal(world.LoadMaterial("materials/plain.mat"), new AssetAccess(world).LoadMaterial(new MaterialAddress("door#Material1", door.ToString())));
        Assert.Equal(world.LoadMaterial("models/door.gltf#Material2"), world.LoadMaterial(new MaterialAddress("door#Material2", door.ToString())));
        Assert.Equal(world.LoadMaterial("materials/plain.mat"), world.LoadMaterial(new MaterialAddress("materials/plain.mat")));
    }

    /// <summary>A model's meshes' parts named as its import describes them: each mesh's name, and its material's, or that material's label where it is named nothing.</summary>
    [Fact]
    public void AModelsMeshPartsAreNamedAsItsImportDescribesThem()
    {
        var surface = new Abyss.Core.Scenes.SceneMaterial();
        Abyss.Core.Scenes.ModelMaterial Material(string? name, string label) => new(name, label, surface, null, null, null, null, null);
        var described = new Abyss.Core.Scenes.ModelDescription(
            null,
            [],
            [],
            [
                new Abyss.Core.Scenes.ModelMesh("Frame", [new Abyss.Core.Scenes.ModelPrimitive("Mesh0/Primitive0", "Frame.Stone", 0)]),
                new Abyss.Core.Scenes.ModelMesh(null, [new("Mesh1/Primitive0", "Mesh", null), new("Mesh1/Primitive1", "Mesh", 1), new("Mesh1/Primitive2", "Mesh", 7)]),
            ],
            [Material("Stone", "Material0"), Material(null, "Material1")],
            []);

        Assert.Equal(
            [new MeshPartName("Mesh0/Primitive0", "Frame", "Stone"), new("Mesh1/Primitive0", "", null), new("Mesh1/Primitive1", "", "Material1"), new("Mesh1/Primitive2", "", null)],
            MeshPartName.Of(described));
    }

    /// <summary>
    /// The name a mistyped one most likely meant, as the build's warning names it: the fewest letters
    /// added, taken away or changed, ignoring case, no more than a third of it and at least two; of
    /// two as near, the first in order, whichever is met first.
    /// </summary>
    [Fact]
    public void TheNearestNameIsTheFewestLettersAway()
    {
        Assert.Equal("pyramid", AddressCodeNames.Nearest("pyramd", ["cube", "pyramid", "pyramids"]));
        Assert.Equal("pyramid", AddressCodeNames.Nearest("pyramd", ["cube", "pyramids", "pyramid"]));
        Assert.Equal("Animals", AddressCodeNames.Nearest("ANIMALS", ["Animals"]));
        Assert.Equal("bat", AddressCodeNames.Nearest("cat", ["hat", "bat"]));
        Assert.Equal("bat", AddressCodeNames.Nearest("cat", ["bat", "hat"]));
        Assert.Equal("abcdefxyz", AddressCodeNames.Nearest("abcdefghi", ["abcdefxyz"]));
        Assert.Null(AddressCodeNames.Nearest("abcdefghi", ["abcdewxyz"]));
        Assert.Equal("xy", AddressCodeNames.Nearest("a", ["xy"]));
        Assert.Null(AddressCodeNames.Nearest("a", ["xyz"]));
        Assert.Null(AddressCodeNames.Nearest("fox", []));
    }

    /// <summary>
    /// The project knows the key the build writes for each addressable file, as the inspector shows
    /// it: none for one not addressable, of a kind no key loads, or whose address a file before it
    /// has; named again as an address or a model's clips change, which can take a name another had.
    /// </summary>
    [Fact]
    public void TheProjectKnowsTheKeyTheBuildWritesForEachFile()
    {
        Write("models/fox.glb");
        Write("textures/fox address.png");
        Write("scenes/moons.scene");
        Write("ui/menu.ui");
        Write("models/rock.gltf");
        Write("a/coin.png");
        Write("b/coin.png");
        Write("textures/sky.webp");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetAddress("models/fox.glb", new AssetAddress("fox")));
        Assert.True(database.SetAddress("textures/fox address.png", new AssetAddress("fox address")));
        Assert.True(database.SetAddress("scenes/moons.scene", new AssetAddress("scenes/moons.scene")));
        Assert.True(database.SetAddress("ui/menu.ui", new AssetAddress("menu")));
        Assert.True(database.SetAddress("a/coin.png", new AssetAddress("coin")));
        Assert.True(database.SetAddress("b/coin.png", new AssetAddress("coin")));
        Assert.True(database.SetAddress("textures/sky.webp", new AssetAddress("sky")));

        Assert.Equal("Addresses.Fox", database.KeyOf("models/fox.glb"));
        Assert.Equal("Addresses.Fox", database.KeyOf("models/fox.glb#Walk"));
        Assert.Equal("Addresses.FoxAddress", database.KeyOf("textures/fox address.png"));
        Assert.Equal("Addresses.Scenes.Moons", database.KeyOf("scenes/moons.scene"));
        Assert.Equal("Addresses.Coin", database.KeyOf("a/coin.png"));
        Assert.Null(database.KeyOf("b/coin.png"));
        Assert.Equal("Addresses.Sky", database.KeyOf("textures/sky.webp"));
        Assert.Null(database.KeyOf("ui/menu.ui"));
        Assert.Null(database.KeyOf("models/rock.gltf"));
        Assert.Null(database.KeyOf("nowhere.png"));

        // A model with clips has a type of its own, FoxAddress, which the image's name was.
        Assert.True(database.SetClipNames("models/fox.glb", ["Walk"]));
        Assert.Equal("Addresses.FoxAddressImage", database.KeyOf("textures/fox address.png"));

        Assert.True(database.SetAddress("models/fox.glb", new AssetAddress("beast")));
        Assert.Equal("Addresses.Beast", database.KeyOf("models/fox.glb"));
        Assert.Equal("Addresses.FoxAddress", database.KeyOf("textures/fox address.png"));

        // A model's clip and its mesh's part by the piece after #; none for a piece it does not name, nor while it is not addressable.
        Assert.True(database.SetModelNames("models/fox.glb", ["Walk"], [new("Mesh0/Primitive0", "Body", "Fur")], [new("Material0", "Fur")]));
        Assert.Equal("Addresses.Beast.Walk", database.KeyOf("models/fox.glb", "Walk"));
        Assert.Equal("Addresses.Beast.Meshes.Body", database.KeyOf("models/fox.glb", "Mesh0/Primitive0"));
        Assert.Equal("Addresses.Beast.Materials.Fur", database.KeyOf("models/fox.glb", "Material0"));
        Assert.Null(database.KeyOf("models/fox.glb", "Mesh1/Primitive0"));
        Assert.True(database.SetModelNames("models/rock.gltf", [], [new("Mesh0/Primitive0", "Rock", null)], []));
        Assert.Null(database.KeyOf("models/rock.gltf", "Mesh0/Primitive0"));
    }
    /// <summary>
    /// A package's file has its key in the package's namespace, named by its path in the package,
    /// as its own build writes it: beside the game's file at the same path, which keeps its own.
    /// </summary>
    [Fact]
    public void APackagesFileHasItsKeyInThePackagesNamespace()
    {
        Write("materials/stone.mat");
        string package = Path.Combine(_root, "..", Path.GetFileName(_root) + "-acme.demo");
        Directory.CreateDirectory(Path.Combine(package, "materials"));
        File.WriteAllText(Path.Combine(package, "materials", "stone.mat"), "x");
        try
        {
            AssetDatabase database = AssetDatabase.Open(_root);
            database.UsePackages([("acme.demo", package)]);
            database.Refresh();
            Assert.True(database.SetAddress("materials/stone.mat", new AssetAddress("materials/stone.mat")));
            Assert.True(database.SetAddress("acme.demo://materials/stone.mat", new AssetAddress("acme.demo://materials/stone.mat")));

            Assert.Equal("Addresses.Materials.Stone", database.KeyOf("materials/stone.mat"));
            Assert.Equal("Acme.Demo.Addresses.Materials.Stone", database.KeyOf("acme.demo://materials/stone.mat"));

            database.NamePackages(new Dictionary<string, string> { ["acme.demo"] = "Acme.Rocks" });
            Assert.Equal("Acme.Rocks.Addresses.Materials.Stone", database.KeyOf("acme.demo://materials/stone.mat"));
            Assert.Equal("Addresses.Materials.Stone", database.KeyOf("materials/stone.mat"));
        }
        finally
        {
            Directory.Delete(package, recursive: true);
        }
    }
}
