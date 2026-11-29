using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// What packages bake of a model's meshes as the editor imports it: the file of a bake, each mesh's
/// bytes by its label; a baker registered by a plugin and let go of with its schedule; a model baked
/// by each baker named, beside its import, and read back as a game plays - from beside the import,
/// and from a pack; and what a plugin asks to be baked kept for the editor to tick.
/// </summary>
public sealed class BakingTests : IDisposable
{
    private const string Pyramid = "models/pyramid.gltf";
    private const string Primitive = "models/pyramid.gltf#Mesh0/Primitive0";
    private const string Counting = "test.counting";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-baking-{Guid.NewGuid():N}");

    public BakingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(_root, "assets", "models", "pyramid.gltf"));
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "pyramid.gltf"), ImportSettings.NothingSaid, Artifact);
    }

    private string Artifact => Path.Combine(_root, "cache", "models", "py", "pyramid" + ModelImporter.Extension);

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

    /// <summary>A bake holds each mesh's bytes by its label, as given; what is not one, or is cut short, is read as nothing.</summary>
    [Fact]
    public void ABakeIsEachMeshsBytesByItsLabel()
    {
        byte[] written = BakedModel.Write([("Mesh0/Primitive0", [1, 2, 3]), ("Mesh1/Primitive0 — the lid", [])]);
        IReadOnlyDictionary<string, byte[]> read = BakedModel.Read(written)!;
        Assert.Equal([1, 2, 3], read["Mesh0/Primitive0"]);
        Assert.Empty(read["Mesh1/Primitive0 — the lid"]);

        Assert.Null(BakedModel.Read([.. written.Take(written.Length - 1)]));
        Assert.Null(BakedModel.Read("ABKX"u8.ToArray().Concat(written.Skip(4)).ToArray()));
        Assert.Null(BakedModel.Read([]));
    }

    /// <summary>
    /// A model is baked by each baker named that a plugin registered, each of its meshes of triangles
    /// handed to it and what it made written beside the import; a game reads it by the mesh, a mesh of
    /// no model's and a baker that baked nothing giving none; baked again, it is read again once the
    /// world lets go of what it read; a baker that throws says so; and the bakers go with their schedule.
    /// </summary>
    [Fact]
    public void AModelIsBakedBesideItsImportAndReadBackAsAGamePlays()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        int before = world.BakersVersion;
        var schedule = new Schedule(world);
        schedule.BakeInEditor(Counting, "Counting", "1", geometry => [(byte)geometry.Triangles, (byte)geometry.Positions.Length]);
        schedule.BakeInEditor("test.failing", "Failing", "1", _ => throw new InvalidOperationException("no room"));
        Assert.NotEqual(before, world.BakersVersion);
        Assert.Equal([new BakerInfo(Counting, "Counting", "1"), new BakerInfo("test.failing", "Failing", "1")], world.Bakers());

        BakeLanded? landed;
        landed = Baked(world, [Counting, "test.failing", "test.nobody"]);
        Assert.Equal(new BakedBy(Counting, "1", 1, null), landed!.Bakers[0]);
        Assert.Equal(("test.failing", "no room"), (landed.Bakers[1].Baker, landed.Bakers[1].Problem));
        Assert.Equal(2, landed.Bakers.Count);
        Assert.True(File.Exists(ModelImporter.BakedOf(Artifact, Counting)));

        world.UseImportedModel(Pyramid, Artifact);
        MeshId mesh = world.LoadMesh(Primitive);
        Assert.Equal([6, 18], world.Baked(mesh, Counting));
        Assert.Null(world.Baked(mesh, "test.failing"));
        Assert.Null(world.Baked(world.CreateMesh(new MeshData { Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f], Indices = [0, 1, 2] }), Counting));

        // Baked again by another version: what was read stays until the world lets go of it.
        schedule.BakeInEditor(Counting, "Counting", "2", geometry => [(byte)(geometry.Triangles * 2)]);
        Baked(world, [Counting]);
        Assert.Equal([6, 18], world.Baked(mesh, Counting));
        world.ForgetBaked(Pyramid);
        Assert.Equal([12], world.Baked(mesh, Counting));

        // And read again once the world is told of the model's import again, as the editor tells it of one made again.
        File.WriteAllBytes(ModelImporter.BakedOf(Artifact, Counting), BakedModel.Write([("Mesh0/Primitive0", [5])]));
        Assert.Equal([12], world.Baked(mesh, Counting));
        world.UseImportedModel(Pyramid, Artifact);
        Assert.Equal([5], world.Baked(mesh, Counting));

        schedule.Dispose();
        Assert.Empty(world.Bakers());
    }

    /// <summary>A baker another schedule registered since, by the same name, stays when the first schedule goes.</summary>
    [Fact]
    public void ABakerRegisteredSinceStaysWhenTheFirstScheduleGoes()
    {
        using World world = World.Create();
        var first = new Schedule(world);
        first.BakeInEditor(Counting, "Counting", "1", _ => null);
        using var second = new Schedule(world);
        second.BakeInEditor(Counting, "Counting", "2", _ => null);
        first.Dispose();
        Assert.Equal([new BakerInfo(Counting, "Counting", "2")], world.Bakers());
    }

    /// <summary>Bakes the pyramid by the bakers named, and waits for what they made: the world stays on the test's thread.</summary>
    private BakeLanded Baked(World world, IReadOnlyList<string> bakers)
    {
        BakeLanded? landed = null;
        using var done = new ManualResetEventSlim();
        world.BakeModel(Artifact, bakers, made =>
        {
            landed = made;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "baked");
        return landed!;
    }

    /// <summary>A baker is named as a file and a pack's entry can carry it.</summary>
    [Fact]
    public void ABakerIsNamedAsAFileCanBe()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        Assert.Throws<ArgumentException>(() => schedule.BakeInEditor("Physics 3D", "Physics 3D", "1", _ => null));
        Assert.Throws<ArgumentException>(() => schedule.BakeInEditor("../up", "Up", "1", _ => null));
        schedule.BakeInEditor("abyss.physics3d", "Physics 3D", "1", _ => null);
    }

    /// <summary>A built game reads a model's bake from its pack, by the model's path and the baker, as the pack names it.</summary>
    [Fact]
    public void ABakeIsReadFromAPack()
    {
        string pack = Path.Combine(_root, Pack.Main);
        AssetGuid model = AssetGuid.Parse("b612f1ee9f5e49a0b04e2e28e9f37485");
        using (PackWriter writer = PackWriter.Create(pack, AssetGuid.Parse("00112233445566778899aabbccddeeff")))
        {
            writer.Add(model, 0, PackEntryKind.Mesh, Pyramid, File.ReadAllBytes(Artifact));
            writer.Add(model, 1, PackEntryKind.Baked, Pyramid + Pack.ModelBakedLabel + Counting, BakedModel.Write([("Mesh0/Primitive0", [9, 8, 7])]));
            Assert.Equal(2, writer.Finish().Entries);
        }

        string empty = Path.Combine(_root, "game", "assets");
        Directory.CreateDirectory(empty);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(empty) });
        world.MountPack(pack);
        MeshId mesh = world.LoadMesh(Primitive);
        Assert.Equal([9, 8, 7], world.Baked(mesh, Counting));
        Assert.Null(world.Baked(mesh, "test.other"));
    }

    /// <summary>A plugin asking for a mesh's model to be baked is kept for the editor, once; a mesh of no model's asks nothing.</summary>
    [Fact]
    public void WhatAPluginAsksToBeBakedIsKeptForTheEditor()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        MeshId mesh = world.LoadMesh(Primitive);
        world.WantBaked(mesh, Counting);
        world.WantBaked(mesh, Counting);
        world.WantBaked(world.CreateMesh(new MeshData { Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f], Indices = [0, 1, 2] }), Counting);
        world.WantBaked(mesh, "test.other");

        Assert.Equal(2, world.BakesWantedCount);
        Assert.Equal([new BakeWanted(Pyramid, Counting), new BakeWanted(Pyramid, "test.other")], world.BakesWanted(0));
        Assert.Equal([new BakeWanted(Pyramid, "test.other")], world.BakesWanted(1));
        Assert.Empty(world.BakesWanted(2));
    }

    /// <summary>A model's mesh is read out of its import as its corners and triangles, by its label, as a baker is handed it.</summary>
    [Fact]
    public void AnImportsMeshIsReadAsItsCornersAndTriangles()
    {
        MeshGeometry geometry = ModelImporter.GeometryOf(Artifact, "Mesh0/Primitive0")!;
        Assert.Equal((18, 18, 6), (geometry.Positions.Length, geometry.Indices.Length, geometry.Triangles));
        Assert.Throws<AbyssException>(() => ModelImporter.GeometryOf(Artifact, "Mesh9/Primitive0"));
    }
}
