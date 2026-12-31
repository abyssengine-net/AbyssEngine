using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A project's models imported into its cache in the background, as its textures are: each model's
/// meshes imported once and again only when it, a file it reads beside it or its settings change,
/// the world told of each as it lands, and the inspector showing the model's settings in its
/// sections and a row for each mesh its import made.
/// </summary>
public sealed class ModelImportTests : IDisposable
{
    private const string Pyramid = "models/pyramid.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-model-imports-{Guid.NewGuid():N}");

    public ModelImportTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Source);
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Source => Path.Combine(Assets, "models", "pyramid.gltf");

    private string Cache => Path.Combine(_game, TextureCache.FolderName);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });

    /// <summary>An editor on the game's world, its project browser on the game's folders: which opens the cache.</summary>
    private static EditorViewModel Editor(World world, string assets)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        return editor;
    }

    /// <summary>Lets every import under way land, and takes them.</summary>
    private static void Landed(EditorViewModel editor)
    {
        editor.Models.Finish();
        editor.Show();
    }

    /// <summary>Runs frames, each with its tick, until an asset gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, Func<AssetState> state)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && state() is not (AssetState.Loaded or AssetState.Failed))
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        return state();
    }

    private ImportViewModel Inspector(EditorViewModel editor, string path = Pyramid)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<ImportViewModel>(project.Inspected);
    }

    /// <summary>Writes a glTF of one square, its buffer in a <c>.bin</c> file beside it.</summary>
    private void Square(string name)
    {
        float[] positions = [0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1];
        ushort[] indices = [0, 2, 1, 0, 3, 2];
        byte[] buffer = [.. positions.SelectMany(BitConverter.GetBytes), .. indices.SelectMany(BitConverter.GetBytes)];
        File.WriteAllBytes(Path.Combine(Assets, "models", name + ".bin"), buffer);

        string gltf = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["asset"] = new { version = "2.0" },
            ["meshes"] = new[] { new { name = "Floor", primitives = new[] { new { attributes = new { POSITION = 0 }, indices = 1 } } } },
            ["accessors"] = new object[]
            {
                new { bufferView = 0, componentType = 5126, count = 4, type = "VEC3", min = new[] { 0, 0, 0 }, max = new[] { 1, 0, 1 } },
                new { bufferView = 1, componentType = 5123, count = 6, type = "SCALAR" },
            },
            ["bufferViews"] = new[] { new { buffer = 0, byteOffset = 0, byteLength = 48 }, new { buffer = 0, byteOffset = 48, byteLength = 12 } },
            ["buffers"] = new[] { new { byteLength = buffer.Length, uri = name + ".bin" } },
        });
        File.WriteAllText(Path.Combine(Assets, "models", name + ".gltf"), gltf);
    }

    /// <summary>
    /// Writes a glTF of a flat grid <paramref name="side"/> corners square, a side long, with texture
    /// coordinates, its buffer in a <c>.bin</c> file beside it: enough triangles that calculating its
    /// normals and tangents takes a while.
    /// </summary>
    private void Grid(string name, int side)
    {
        var positions = new List<float>();
        var uvs = new List<float>();
        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                positions.AddRange([x / (side - 1f), 0f, z / (side - 1f)]);
                uvs.AddRange([x / (side - 1f), z / (side - 1f)]);
            }
        }

        var indices = new List<uint>();
        for (int z = 0; z < side - 1; z++)
        {
            for (int x = 0; x < side - 1; x++)
            {
                uint corner = (uint)((z * side) + x);
                indices.AddRange([corner, corner + (uint)side, corner + 1, corner + 1, corner + (uint)side, corner + (uint)side + 1]);
            }
        }

        byte[] buffer = [.. positions.SelectMany(BitConverter.GetBytes), .. uvs.SelectMany(BitConverter.GetBytes), .. indices.SelectMany(BitConverter.GetBytes)];
        File.WriteAllBytes(Path.Combine(Assets, "models", name + ".bin"), buffer);
        (int positionBytes, int uvBytes) = (positions.Count * 4, uvs.Count * 4);

        string gltf = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["asset"] = new { version = "2.0" },
            ["meshes"] = new[] { new { name = "Grid", primitives = new[] { new { attributes = new { POSITION = 0, TEXCOORD_0 = 1 }, indices = 2 } } } },
            ["accessors"] = new object[]
            {
                new { bufferView = 0, componentType = 5126, count = side * side, type = "VEC3", min = new[] { 0, 0, 0 }, max = new[] { 1, 0, 1 } },
                new { bufferView = 1, componentType = 5126, count = side * side, type = "VEC2" },
                new { bufferView = 2, componentType = 5125, count = indices.Count, type = "SCALAR" },
            },
            ["bufferViews"] = new[]
            {
                new { buffer = 0, byteOffset = 0, byteLength = positionBytes },
                new { buffer = 0, byteOffset = positionBytes, byteLength = uvBytes },
                new { buffer = 0, byteOffset = positionBytes + uvBytes, byteLength = indices.Count * 4 },
            },
            ["buffers"] = new[] { new { byteLength = buffer.Length, uri = name + ".bin" } },
        });
        File.WriteAllText(Path.Combine(Assets, "models", name + ".gltf"), gltf);
    }

    /// <summary>
    /// Settings applied while the model's import is still under way are imported after it, never beside
    /// it, so the import left in the cache is the one they say: here one at twice the scale with no
    /// normals or tangents, after one that calculates both for a large grid, which takes far longer.
    /// </summary>
    [Fact]
    public void SettingsAppliedDuringAnImportAreImportedAfterIt()
    {
        const string grid = "models/grid.gltf";
        Grid("grid", 200);
        AssetDatabase opened = AssetDatabase.Open(Assets);
        Assert.True(opened.Set(grid, opened.SettingsOf(grid) with { Normals = ImportNormals.Calculate, Tangents = ImportTangents.Calculate }));

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Assert.True(editor.Models.IsImporting(grid), "calculating, as the project opens");

        AssetDatabase database = editor.Project.Database;
        ImportSettings quick = database.SettingsOf(grid) with { Normals = ImportNormals.None, Tangents = ImportTangents.None, Scale = ImportSettings.ScaleOf(2f) };
        Assert.True(database.Set(grid, quick));
        editor.Models.Applied(grid, quick);
        Landed(editor);

        MeshId mesh = world.LoadMesh(grid + "#Mesh0/Primitive0");
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(mesh)));
        MeshGeometry shape = Assert.IsType<MeshGeometry>(world.MeshGeometry(mesh));
        Assert.Equal(2f, shape.Positions.Max(position => position.X), 3);
    }

    /// <summary>
    /// A project opened imports its models into the cache beside its folders, saying so in the
    /// status bar while it does; once one lands, the world reads its meshes out of the import.
    /// </summary>
    [Fact]
    public void AProjectOpenedImportsItsModelsIntoItsCache()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);

        Assert.True(editor.Models.Busy);
        Assert.True(editor.Models.IsImporting(Pyramid));
        Assert.Equal("Importing 1 of 1 · pyramid.gltf", editor.Models.Status);

        Landed(editor);

        Assert.False(editor.Models.Busy);
        Assert.Null(editor.Models.Status);
        Assert.True(File.Exists(Path.Combine(Cache, ModelCache.ManifestName)));

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported(Pyramid));
        Assert.Equal(Pyramid, held.Source);
        Assert.Equal(new ImportedModel(1, 0, 18, 6, 900, Textures: 1), held.Made);
        Assert.Equal(ModelImporter.Version, held.Importer);
        Assert.Empty(held.Beside);

        string artifact = Assert.IsType<string>(editor.Models.ArtifactOf(Pyramid));
        Assert.StartsWith(Path.Combine(Cache, "models"), artifact, StringComparison.Ordinal);
        Assert.EndsWith(editor.Project.Database.IdOf(Pyramid) + ModelImporter.Extension, artifact, StringComparison.Ordinal);

        MeshId mesh = world.LoadMesh(Pyramid + "#Mesh0/Primitive0");
        Assert.Equal(AssetState.Loading, world.StateOf(mesh));
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(mesh)));
    }

    /// <summary>
    /// Asked for again with nothing changed, a model's import is kept as it is; Reimport imports it
    /// from its file all the same, and the Project panel offers it for the model and for a folder
    /// holding it, not for a file nothing imports.
    /// </summary>
    [Fact]
    public void ReimportImportsAModelAgainWhateverItsImportHolds()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        string artifact = Assert.IsType<string>(editor.Models.ArtifactOf(Pyramid));
        DateTime made = File.GetLastWriteTimeUtc(artifact);

        Thread.Sleep(20);
        editor.Models.Want(Pyramid);
        Landed(editor);
        Assert.Equal(made, File.GetLastWriteTimeUtc(artifact));

        editor.Reimport([Pyramid]);
        Assert.True(editor.Models.IsImporting(Pyramid));
        Landed(editor);
        Assert.True(File.GetLastWriteTimeUtc(artifact) > made, "imported again");
        Assert.Null(editor.Models.ProblemOf(Pyramid));

        ProjectViewModel project = editor.Project;
        ProjectItemViewModel model = project.Entries.Single(entry => entry.AssetPath == Pyramid);
        Assert.Equal([Pyramid], project.ReimportableIn([model]));
        Assert.Contains(Pyramid, project.ReimportableIn([project.Tops[0]]));
        File.WriteAllText(Path.Combine(Assets, "notes.txt"), "nothing to import");
        project.Rescan();
        Assert.Empty(project.ReimportableIn(project.Entries.Where(entry => entry.Name == "notes.txt")));
    }

    /// <summary>
    /// A model's clips and its meshes' parts are named in its sidecar as it is imported, for the keys
    /// the build writes of them, which it cannot read from the model; one with no clips names none,
    /// and opened again with nothing changed, the sidecar is left as it was.
    /// </summary>
    [Fact]
    public void AModelsClipsAreNamedInItsSidecarAsItIsImported()
    {
        File.Copy(SampleDoor(), Path.Combine(Assets, "models", "door.gltf"));
        string sidecar = Path.Combine(Assets, "models", "door.gltf.abyss");
        using (World world = Project())
        {
            EditorViewModel editor = Editor(world, Assets);
            Landed(editor);
            Assert.Equal(["Open", "Close"], editor.Project.Database.ClipNamesOf("models/door.gltf"));
            Assert.Empty(editor.Project.Database.ClipNamesOf(Pyramid));
            Assert.Equal([new MeshPartName("Mesh0/Primitive0", "Frame", "Stone"), new("Mesh1/Primitive0", "Panel", "Wood")], editor.Project.Database.MeshPartsOf("models/door.gltf"));
            Assert.Equal([new MeshPartName("Mesh0/Primitive0", "Pyramid", "Stone")], editor.Project.Database.MeshPartsOf(Pyramid));
            Assert.Equal([new MaterialSlotName("Material0", "Stone"), new("Material1", "Wood")], editor.Project.Database.MaterialSlotsOf("models/door.gltf"));
            Assert.Equal([new MaterialSlotName("Material0", "Stone")], editor.Project.Database.MaterialSlotsOf(Pyramid));
        }

        Assert.Equal(["Open", "Close"], AssetDatabase.Open(Assets).ClipNamesOf("models/door.gltf"));
        Assert.DoesNotContain("\"clips\"", File.ReadAllText(Path.Combine(Assets, "models", "pyramid.gltf.abyss")), StringComparison.Ordinal);
        Assert.Contains("\"meshes\"", File.ReadAllText(Path.Combine(Assets, "models", "pyramid.gltf.abyss")), StringComparison.Ordinal);

        // A model imported before its clips and meshes were named, its import current in the cache, is named as it is used.
        Assert.True(AssetDatabase.Open(Assets).SetModelNames("models/door.gltf", [], [], []));
        using (World cached = Project())
        {
            EditorViewModel editor = Editor(cached, Assets);
            Landed(editor);
            Assert.False(editor.Models.IsImporting("models/door.gltf"));
        }

        Assert.Equal(["Open", "Close"], AssetDatabase.Open(Assets).ClipNamesOf("models/door.gltf"));
        Assert.Equal(["Frame", "Panel"], AssetDatabase.Open(Assets).MeshPartsOf("models/door.gltf").Select(part => part.Mesh));

        DateTime written = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(sidecar, written);
        using (World again = Project())
        {
            Landed(Editor(again, Assets));
        }

        Assert.Equal(written, File.GetLastWriteTimeUtc(sidecar));
    }

    /// <summary>The door the sample game has, which has two clips: Open and Close.</summary>
    private static string SampleDoor()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", "door.gltf");
            }
        }

        throw new InvalidOperationException("the repository was not found above the tests");
    }

    /// <summary>
    /// A model current in the cache is not imported again when the project is opened again; one
    /// only touched is not either, and one changed is.
    /// </summary>
    [Fact]
    public void OnlyAModelThatChangedIsImportedAgain()
    {
        using (World first = Project())
        {
            Landed(Editor(first, Assets));
        }

        string artifact = Directory.GetFiles(Path.Combine(Cache, "models"), "*" + ModelImporter.Extension, SearchOption.AllDirectories).Single();
        DateTime written = File.GetLastWriteTimeUtc(artifact);

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Assert.False(editor.Models.Busy, "current, so nothing to import");

        File.SetLastWriteTimeUtc(Source, DateTime.UtcNow.AddMinutes(1));
        editor.Models.Sync();
        Assert.True(editor.Models.Busy, "its time differs, so its hash is asked");
        Landed(editor);
        Assert.Equal(written, File.GetLastWriteTimeUtc(artifact));
        editor.Models.Sync();
        Assert.False(editor.Models.Busy, "and recorded as it is now");

        File.WriteAllText(Source, File.ReadAllText(Source).Replace("\"Pyramid\"", "\"Spire\"", StringComparison.Ordinal));
        editor.Models.Sync();
        Assert.True(editor.Models.IsImporting(Pyramid));
        Landed(editor);
        Assert.Equal("Spire", Assert.Single(ModelImporter.Contents(artifact)).Name);
    }

    /// <summary>
    /// A model whose buffer is a file beside it records that file, and is imported again when only
    /// that file changes.
    /// </summary>
    [Fact]
    public void AFileAModelReadsBesideItIsPartOfItsSource()
    {
        Square("floor");
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported("models/floor.gltf"));
        Assert.Equal("models/floor.bin", Assert.Single(held.Beside).Path);
        Assert.Equal(new ImportedModel(1, 1, 4, 2, held.Made.Bytes), held.Made);

        editor.Models.Sync();
        Assert.False(editor.Models.Busy);

        byte[] buffer = File.ReadAllBytes(Path.Combine(Assets, "models", "floor.bin"));
        buffer[0] = 0x80;
        File.WriteAllBytes(Path.Combine(Assets, "models", "floor.bin"), buffer);
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "models", "floor.bin"), DateTime.UtcNow.AddMinutes(1));
        editor.Models.Sync();
        Assert.True(editor.Models.IsImporting("models/floor.gltf"));
    }

    /// <summary>
    /// A model's inspector: its settings in its Scene and Geometry sections, what nothing said
    /// is shown as what it is, a row for each mesh its import made; and a setting applied written
    /// down and imported again, the rows then what the new import made.
    /// </summary>
    [Fact]
    public void TheInspectorShowsAModelsImportAndAppliesASettingToIt()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ImportViewModel import = Inspector(editor);

        Assert.True(import.IsModel);
        Assert.True(import.Importing);
        import.Poll();
        Assert.Empty(import.Meshes);

        Landed(editor);
        import.Poll();
        Assert.False(import.Importing);
        Assert.Equal(1f, import.ScaleFactor);
        Assert.False(import.ConvertAxes);
        Assert.Equal(ImportIndexFormat.Auto, import.IndexFormat);
        Assert.Equal(ImportNormals.Import, import.Normals);
        Assert.Equal(60, import.SmoothingAngle);
        Assert.False(import.SmoothingApplies, "grayed while normals are imported");
        Assert.Equal(ImportTangents.Import, import.Tangents);
        Assert.Equal(ImportShapeNormals.Import, import.BlendShapeNormals);
        Assert.True(import.BlendShapeNormalsApply);
        Assert.True(import.CastShadows && import.ReceiveShadows && import.ImportCameras);

        ImportedMesh mesh = Assert.Single(import.Meshes);
        (string counts, string details) = ImportViewModel.Describe(mesh);
        Assert.Equal(("Pyramid", "Mesh0/Primitive0"), (mesh.Name, mesh.Label));
        Assert.Equal("18 vertices · 6 triangles", counts);
        Assert.Equal("position, normal, UV0, tangent · 16-bit indices · 900 bytes · 0.7 × 0.7 × 0.7", details);

        // A mesh's key while the model is addressable, and none before.
        Assert.Null(import.KeyOf(mesh));
        Assert.Empty(import.KeysOf(Assert.Single(import.MaterialSlots)));
        Assert.True(editor.Project.Database.SetAddress(Pyramid, new AssetAddress("pyramid")));
        Assert.Equal("Addresses.Pyramid.Meshes.Pyramid", import.KeyOf(mesh));
        Assert.Equal(["Addresses.Pyramid.Materials.Stone"], import.KeysOf(Assert.Single(import.MaterialSlots)));

        import.Normals = ImportNormals.Calculate;
        Assert.True(import.SmoothingApplies);
        import.SmoothingAngle = 30;
        import.Tangents = ImportTangents.None;
        import.BlendShapeNormals = ImportShapeNormals.Calculate;
        import.CastShadows = false;
        import.ImportCameras = false;
        import.ScaleFactor = 2f;
        import.ScaleFactor = -1f;
        Assert.Equal(2f, import.ScaleFactor);
        Assert.True(import.Changed);
        Assert.True(import.Save());
        Assert.Empty(import.Note);
        Assert.True(editor.Models.IsImporting(Pyramid));

        Landed(editor);
        import.Poll();
        mesh = Assert.Single(import.Meshes);
        Assert.Equal(["position", "normal", "UV0"], mesh.Streams);
        Assert.Equal("position, normal, UV0 · 16-bit indices · 612 bytes · 1.4 × 1.4 × 1.4", ImportViewModel.Describe(mesh).Details);

        ImportSettings said = AssetDatabase.Open(Assets).SettingsOf(Pyramid);
        Assert.Equal((ImportNormals.Calculate, 30u, ImportTangents.None, 2f), (said.Normals, said.SmoothingDegrees, said.Tangents, said.ScaleFactor));
        Assert.Equal(ImportShapeNormals.Calculate, said.BlendShapeNormals);
        Assert.Equal((false, true, false), (said.CastsShadows, said.ReceivesShadows, said.ImportsCameras));

        // Normals left out gray the tangents, which come with them, and the blend shapes' normals; and
        // so do blend shapes left out.
        import.Normals = ImportNormals.None;
        Assert.False(import.TangentsApply);
        Assert.False(import.BlendShapeNormalsApply);
        import.Normals = ImportNormals.Import;
        import.ImportBlendShapes = false;
        Assert.False(import.BlendShapeNormalsApply);
    }

    /// <summary>A model that cannot be imported says why, in its inspector and in the log, and has no import to draw.</summary>
    [Fact]
    public void AModelThatCannotBeImportedSaysWhy()
    {
        File.WriteAllText(Path.Combine(Assets, "models", "broken.gltf"), "nothing like a model");
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        Assert.Contains("broken.gltf", editor.Models.ProblemOf("models/broken.gltf"), StringComparison.Ordinal);
        Assert.Null(editor.Models.ArtifactOf("models/broken.gltf"));

        ImportViewModel import = Inspector(editor, "models/broken.gltf");
        import.Poll();
        Assert.NotNull(import.Problem);
        Assert.Empty(import.Meshes);
    }

    /// <summary>A model cache opened before any other makes the cache folder as a texture cache does, out of version control.</summary>
    [Fact]
    public void AModelCacheOpenedFirstKeepsTheCacheOutOfVersionControl()
    {
        Assert.True(new ModelCache().Open(_game));

        Assert.Equal("# The editor's, made again whenever it is deleted.\n*\n", File.ReadAllText(Path.Combine(Cache, ".gitignore")));
    }

    /// <summary>
    /// The cache's record of models is read back as it was written - every setting that made its
    /// meshes, blend shapes and cameras with them, and the shadows its prefab was made with - and one
    /// that cannot be read is no record.
    /// </summary>
    [Fact]
    public void TheModelCachesRecordIsReadBackAsItWasWritten()
    {
        var cache = new ModelCache();
        Assert.True(cache.Open(_game));
        var id = new AssetGuid(Guid.NewGuid());
        var settings = new ImportSettings(ImportAxes.Convert, default, default, default, Scale: ImportSettings.ScaleOf(0.01f), Normals: ImportNormals.Calculate, SmoothingAngle: 31)
        {
            BlendShapeNormals = ImportShapeNormals.None,
            ImportCameras = ImportSettings.Off,
        };
        var entry = new CachedModel(
            Pyramid,
            1234,
            new DateTime(2026, 10, 3, 5, 0, 0, DateTimeKind.Utc),
            [new CachedBeside("models/pyramid.bin", 56, new DateTime(2026, 10, 3, 4, 0, 0, DateTimeKind.Utc))],
            "ab12",
            settings.MeshSettings(),
            ModelImporter.Version,
            new ImportedModel(2, 1, 40, 20, 4096, 3, 1),
            KeepsHierarchy: true,
            Prefab: ModelPrefab.Version,
            CastsShadows: false,
            Scene: SceneDocument.CurrentVersion,
            Packed: [new CachedBeside("textures/rough.png", 78, new DateTime(2026, 10, 3, 3, 0, 0, DateTimeKind.Utc))]);
        cache.Record(id, entry);

        var again = new ModelCache();
        Assert.True(again.Open(_game));
        CachedModel read = Assert.IsType<CachedModel>(again.Of(id));
        Assert.Equal(entry with { Beside = [], Packed = null }, read with { Beside = [], Packed = null });
        Assert.Equal(entry.Beside, read.Beside);
        Assert.Equal(entry.Packed, read.Packed);
        Assert.Null(again.Current(id, Assets, settings));

        File.WriteAllText(Path.Combine(Cache, ModelCache.ManifestName), "{ nope");
        var broken = new ModelCache();
        Assert.True(broken.Open(_game));
        Assert.Equal(0, broken.Count);
        Assert.Contains("could not be read", broken.Problem, StringComparison.Ordinal);

        Assert.False(new ModelCache().Open(string.Empty), "no project, no cache");
    }

    /// <summary>
    /// A model's prefab is current only in the scene format this build writes: one an older build wrote, which the
    /// reader refuses, is made again as the project is looked at, not kept as current and left out of a build.
    /// </summary>
    [Fact]
    public void APrefabAnOlderBuildWroteIsMadeAgain()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        Landed(editor);
        AssetGuid id = database.IdOf(Pyramid);
        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported(Pyramid));
        Assert.Equal(SceneDocument.CurrentVersion, held.Scene);

        // As an older build left it: its prefab in the format that build wrote, and its record of the prefab's maker
        // the same, as the scene format changed and the prefab's maker did not.
        string prefab = ModelImporter.PrefabOf(editor.Models.ArtifactOf(Pyramid)!);
        File.WriteAllText(prefab, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(prefab), "\"abyssScene\":\\s*\\d+", "\"abyssScene\": 9"));
        editor.Models.Cache.Record(id, held with { Scene = 0 });
        Assert.Null(new PrefabFolder(database).Open(id, Pyramid, out string refused));
        Assert.Contains("version 9", refused, StringComparison.Ordinal);

        editor.Models.Sync();
        Landed(editor);
        Assert.Equal(SceneDocument.CurrentVersion, Assert.IsType<CachedModel>(editor.Models.Imported(Pyramid)).Scene);
        Assert.NotNull(new PrefabFolder(database).Open(id, Pyramid, out _));
    }

    /// <summary>
    /// A model imported again is told to the world again, which reads its meshes again in place;
    /// one current when the project opens is told once, and a sync that finds it current tells
    /// nothing more.
    /// </summary>
    [Fact]
    public void AModelImportedAgainIsToldToTheWorldAgain()
    {
        using World world = Project();
        var told = new Counting(world);
        var imports = new ModelImports(told);
        AssetDatabase database = AssetDatabase.Open(Assets);

        imports.Open(_game, database, () => [Pyramid]);
        imports.Finish();
        imports.Pump();
        Assert.Equal(1, told.Posts);

        imports.Sync();
        imports.Pump();
        Assert.Equal(1, told.Posts);

        imports.Want(Pyramid);
        imports.Finish();
        imports.Pump();
        Assert.Equal(2, told.Posts);
    }

    /// <summary>A scene of one instance of the pyramid.</summary>
    private static SceneDocument Instanced(AssetDatabase database) => new()
    {
        Assets = { new SceneAsset { Name = "pyramid", Kind = SceneAssetKind.Prefab, Path = Pyramid, Guid = database.IdOf(Pyramid) } },
        Entities = { new SceneEntity { Id = 77, Prefab = "pyramid" } },
    };

    /// <summary>
    /// An import lands as a prefab too, kept beside it, which a scene instancing the model builds:
    /// one entity named after the file drawing the model's mesh in its stone, its tiles the image
    /// the import made of the one the model carries, which the world is told of.
    /// </summary>
    [Fact]
    public void AModelLandsAsAPrefabThatAnInstanceBuilds()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;

        Assert.Null(new PrefabFolder(database).Open(database.IdOf(Pyramid), Pyramid, out string early));
        Assert.Contains("not been imported yet", early, StringComparison.Ordinal);

        Landed(editor);
        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported(Pyramid));
        Assert.Equal((ModelPrefab.Version, false), (held.Prefab, held.KeepsHierarchy));
        Assert.True(File.Exists(ModelImporter.PrefabOf(editor.Models.ArtifactOf(Pyramid)!)));

        SceneExpansion expanded = PrefabExpansion.Expand(Instanced(database), new PrefabFolder(database));
        Assert.Empty(expanded.Notes);
        SceneEntity pyramid = Assert.Single(expanded.Document.Entities);
        Assert.Equal(("pyramid", 77ul), (pyramid.Name, pyramid.Id));

        SceneAsset mesh = expanded.Document.Assets.Single(asset => asset.Name == pyramid.Mesh);
        Assert.Equal((Pyramid + "#Mesh0/Primitive0", database.IdOf(Pyramid)), (mesh.Path, mesh.Guid));
        SceneMaterial stone = expanded.Document.Assets.Single(asset => asset.Name == pyramid.Material).Material!;
        // The model says its color linear, as Bevy's material holds it; a scene's material says it in sRGB.
        Assert.Equal((Color.FromLinear(new System.Numerics.Vector4(0.82f, 0.8f, 0.76f, 1f)), 0.75f), (stone.BaseColor, stone.Roughness));
        Assert.Equal(Pyramid + "#Texture0", expanded.Document.Assets.Single(asset => asset.Name == stone.Texture).Path);

        SceneLoad built = SceneFile.Apply(world, Instanced(database), world.CreateScene(), database, new PrefabFolder(database));
        Assert.Empty(built.Notes);
        Assert.Equal("pyramid", world.EntityName(Assert.Single(built.Entities)));

        // Read from the import at once, as an image the editor imported is.
        ImageId tiles = world.LoadImage(Pyramid + "#Texture0");
        Assert.Equal(AssetState.Loaded, world.StateOf(tiles));
    }

    /// <summary>
    /// Preserve Hierarchy applied makes the prefab again, with a root of its own above the model's
    /// one node, and leaves the meshes as they were imported.
    /// </summary>
    [Fact]
    public void PreserveHierarchyMakesThePrefabAgainAndLeavesTheMeshes()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        string artifact = editor.Models.ArtifactOf(Pyramid)!;
        DateTime meshes = File.GetLastWriteTimeUtc(artifact);

        ImportViewModel import = Inspector(editor);
        import.Poll();
        Assert.False(import.PreserveHierarchy);
        import.PreserveHierarchy = true;
        Assert.True(import.Save());
        Assert.True(editor.Models.IsImporting(Pyramid));
        Landed(editor);

        Assert.Equal(meshes, File.GetLastWriteTimeUtc(artifact));
        Assert.True(AssetDatabase.Open(Assets).SettingsOf(Pyramid).KeepsHierarchy);
        Assert.True(editor.Models.Imported(Pyramid)!.KeepsHierarchy);

        AssetDatabase database = editor.Project.Database;
        SceneDocument prefab = new PrefabFolder(database).Open(database.IdOf(Pyramid), Pyramid, out _)!;
        Assert.Equal(["pyramid", "Pyramid"], prefab.Entities.Select(entity => entity.Name));
        Assert.Null(prefab.Entities[0].Mesh);
        Assert.NotNull(prefab.Entities[1].Mesh);

        editor.Models.Sync();
        Assert.False(editor.Models.Busy, "current as it is");
    }

    /// <summary>A model's import description is read once, and again only after its file is written again.</summary>
    [Fact]
    public void AModelsDescriptionIsReadAgainOnlyOnceItsFileIsWritten()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ModelDescription first = Assert.IsType<ModelDescription>(editor.Models.DescriptionOf(Pyramid));
        Assert.Same(first, editor.Models.DescriptionOf(Pyramid));

        string described = ModelImporter.DescriptionOf(editor.Models.ArtifactOf(Pyramid)!);
        File.SetLastWriteTimeUtc(described, File.GetLastWriteTimeUtc(described).AddSeconds(1));
        ModelDescription again = Assert.IsType<ModelDescription>(editor.Models.DescriptionOf(Pyramid));
        Assert.NotSame(first, again);
        Assert.Equal(first.Meshes.Count, again.Meshes.Count);
    }

    /// <summary>
    /// An import whose description is gone is made again rather than kept, since its prefab is
    /// made of the description.
    /// </summary>
    [Fact]
    public void AnImportWhoseDescriptionIsGoneIsMadeAgain()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        string described = ModelImporter.DescriptionOf(editor.Models.ArtifactOf(Pyramid)!);
        File.Delete(described);

        ImportViewModel import = Inspector(editor);
        import.Poll();
        import.PreserveHierarchy = true;
        Assert.True(import.Save());
        Landed(editor);

        Assert.True(File.Exists(described));
        AssetDatabase database = editor.Project.Database;
        Assert.Equal(2, new PrefabFolder(database).Open(database.IdOf(Pyramid), Pyramid, out _)!.Entities.Count);
    }

    /// <summary>
    /// A texture the model carries that could not be imported is said in the log and not told to
    /// the world, which would find nothing there: an image of it already loaded is left as it is,
    /// and nothing is said of an import that was never made.
    /// </summary>
    [Fact]
    public void ATextureThatCouldNotBeImportedIsNotToldToTheWorld()
    {
        File.WriteAllText(Source, System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(Source),
            "\"data:image/png;base64,[^\"]*\"",
            "\"data:image/jpeg;base64,bm90IGEgcGljdHVyZQ==\""));

        using World world = Project();
        world.LoadImage(Pyramid + "#Texture0");
        LogReader reader = LogReader.FromNow();

        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        Assert.Equal((0u, 1u), (editor.Models.Imported(Pyramid)!.Made.Textures, editor.Models.Imported(Pyramid)!.Made.TexturesRefused));

        var said = new List<LogEntry>();
        reader.Read(said);
        Assert.Contains(said, entry => entry.Message.Contains("pyramid.gltf#Texture0 could not be imported", StringComparison.Ordinal));
        Assert.DoesNotContain(said, entry => entry.Message.Contains("#Texture0's import could not be read", StringComparison.Ordinal));
    }

    /// <summary>
    /// A model's prefab made again is said, and an instance built of it before is built again of
    /// it: Preserve Hierarchy turned on gives it a root of its own, the node under it, and where the
    /// scene put it stays.
    /// </summary>
    [Fact]
    public void AnInstanceFollowsItsModelsPrefabMadeAgain()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        var made = new List<AssetGuid>();
        editor.Models.PrefabMade += made.Add;
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        Assert.Equal([database.IdOf(Pyramid)], made);

        var built = new BuiltPrefabs();
        SceneLoad load = SceneFile.Apply(world, Instanced(database), world.CreateScene(), database, built.Reading(new PrefabFolder(database)));
        ulong placed = Assert.Single(load.Entities);
        Transform moved = world.ReadTransform(placed)!.Value;
        moved.TranslationX = 3f;
        world.WriteTransform(placed, moved);

        ImportViewModel import = Inspector(editor);
        import.Poll();
        import.PreserveHierarchy = true;
        Assert.True(import.Save());
        Landed(editor);
        Assert.Equal(2, made.Count);

        // Picked in the hierarchy as it is built again.
        editor.Refresh();
        editor.Refresh();
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == placed));

        var current = new PrefabFolder(database);
        IReadOnlyList<AssetGuid> changed = built.Changed(current);
        Assert.Equal([database.IdOf(Pyramid)], changed);

        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, load.Scene, changed, built.Before(current), built.Reading(current), database);
        Assert.Equal(1, refreshed.Instances);
        Assert.Empty(refreshed.Notes);

        ulong[] now = SceneFile.EntitiesIn(world, load.Scene);
        ulong root = now.Single(entity => world.EntityName(entity) == "pyramid");
        Assert.Equal(root, world.ParentOf(now.Single(entity => world.EntityName(entity) == "Pyramid")));
        Assert.Equal(3f, world.ReadTransform(root)!.Value.TranslationX, 3);
        Assert.Equal((placed, root), Assert.Single(refreshed.Remade));

        // Told, the editor's pick follows it.
        editor.Respawned(refreshed.Remade);
        editor.Refresh();
        editor.Refresh();
        Assert.Equal([root], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// An instance drawn with material files its model's materials were extracted into follows its
    /// model given others, after those files were deleted: what it was drawn as is the prefab's
    /// still, by its path, though the file has no identity any more - not a material the scene gave
    /// it, which it would have kept.
    /// </summary>
    [Fact]
    public void AnInstanceFollowsItsModelsMaterialsWhenTheFilesItWasDrawnAsAreGone()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "materials"));
        File.WriteAllText(Path.Combine(Assets, "materials", "red.mat"), MaterialFiles.New);
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);
        import.Poll();
        Assert.True(import.ExtractMaterials());
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        var built = new BuiltPrefabs();
        SceneLoad load = SceneFile.Apply(world, Instanced(database), world.CreateScene(), database, built.Reading(new PrefabFolder(database)));
        ulong placed = Assert.Single(load.Entities);
        Assert.Equal("models/materials/Stone.mat", world.PathOf(world.MeshOf(placed)!.Value.Material));

        Directory.Delete(Path.Combine(Assets, "models", "materials"), recursive: true);
        foreach (string sidecar in Directory.GetFiles(Path.Combine(Assets, "models"), "Materials*" + AssetDatabase.Sidecar))
        {
            File.Delete(sidecar);
        }

        database.Refresh();
        import.SetMaterial("Stone", "materials/red.mat");
        Assert.True(import.Save());
        Landed(editor);

        var current = new PrefabFolder(database);
        IReadOnlyList<AssetGuid> changed = built.Changed(current);
        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, load.Scene, changed, built.Before(current), built.Reading(current), database);
        Assert.Equal(1, refreshed.Instances);

        ulong again = Assert.Single(SceneFile.EntitiesIn(world, load.Scene));
        Assert.Equal("materials/red.mat", world.PathOf(world.MeshOf(again)!.Value.Material));
    }

    /// <summary>
    /// An instance unpacked from the hierarchy is the scene's own - no prefab's mark on it, nothing
    /// of it named the prefab's - and one Ctrl+Z makes it the instance it was, Ctrl+Y unpacks it again.
    /// </summary>
    [Fact]
    public void AnInstanceUnpackedIsTheScenesAndAnUndoPacksItAgain()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        SceneLoad load = SceneFile.Apply(world, Instanced(database), world.CreateScene(), database, new PrefabFolder(database));
        ulong placed = Assert.Single(load.Entities);
        ComponentId mark = world.ComponentByName("PrefabInstance")!.Value;
        bool Marked() => world.ComponentsOf(placed).Contains(mark);
        Assert.True(Marked());

        editor.Refresh();
        editor.Refresh();
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == placed));
        Assert.True(editor.Hierarchy.Edits.Unpack(completely: false));
        Assert.False(Marked());
        Assert.Null(Assert.Single(SceneFile.Capture(world, [placed], database, new PrefabFolder(database)).Document.Entities).Prefab);

        editor.History.Undo.Execute();
        Assert.True(Marked());
        Assert.Equal(77ul, Assert.Single(SceneFile.Capture(world, [placed], database, new PrefabFolder(database)).Document.Entities).Id);

        editor.History.Redo.Execute();
        Assert.False(Marked());
    }

    /// <summary>
    /// An instance dragged onto another in the hierarchy goes inside it, an instance of its own
    /// there; unpacked completely, the one it is in takes it with it, and one Ctrl+Z packs both.
    /// </summary>
    [Fact]
    public void AnInstanceDroppedInAnotherIsUnpackedCompletelyWithIt()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        SceneDocument two = Instanced(database);
        two.Entities.Add(new SceneEntity { Id = 78, Name = "Spare", Prefab = "pyramid" });
        SceneLoad load = SceneFile.Apply(world, two, world.CreateScene(), database, new PrefabFolder(database));
        ulong spare = load.Entities.Single(entity => world.EntityName(entity) == "Spare");
        ulong outer = load.Entities.Single(entity => entity != spare);
        ComponentId mark = world.ComponentByName("PrefabInstance")!.Value;
        bool Marked(ulong entity) => world.ComponentsOf(entity).Contains(mark);
        EntityViewModel Row(ulong entity) => editor.Hierarchy.Entities.Single(row => row.Id == entity);

        editor.Refresh();
        editor.Refresh();
        Assert.Null(editor.Hierarchy.Edits.WhyNotDragged(Row(spare)));
        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAt(Row(spare), Row(outer), DropSide.Onto)!));
        Assert.Equal(outer, world.ParentOf(spare));
        Assert.True(Marked(spare));

        editor.Refresh();
        editor.Hierarchy.Click(Row(outer));
        Assert.True(editor.Hierarchy.Edits.Unpack(completely: true));
        Assert.False(Marked(outer));
        Assert.False(Marked(spare));

        editor.History.Undo.Execute();
        Assert.True(Marked(outer));
        Assert.True(Marked(spare));
        Assert.Equal(outer, world.ParentOf(spare));
    }

    /// <summary>The prefab a model's import landed as, read from beside it.</summary>
    private static SceneDocument PrefabOf(EditorViewModel editor, string path)
    {
        AssetDatabase database = editor.Project.Database;
        return new PrefabFolder(database).Open(database.IdOf(path), path, out string why) ?? throw new InvalidOperationException(why);
    }

    /// <summary>
    /// A model's material given a material file in its Materials section is drawn as that file once
    /// applied: its prefab made again, naming the file, its meshes not imported again; given back its
    /// own, its prefab is the import's again; and a slot not applied is reverted.
    /// </summary>
    [Fact]
    public void AModelsMaterialGivenAFileIsDrawnAsThatFile()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "materials"));
        File.WriteAllText(Path.Combine(Assets, "materials", "red.mat"), MaterialFiles.New);
        File.WriteAllText(Path.Combine(Assets, "materials", "blue.mat"), MaterialFiles.New);
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        string artifact = editor.Models.ArtifactOf(Pyramid)!;
        DateTime imported = File.GetLastWriteTimeUtc(artifact);

        ImportViewModel import = Inspector(editor);
        import.Poll();
        Assert.Equal([new ModelMaterialSlot("Stone", null)], import.MaterialSlots);

        import.SetMaterial("Stone", "materials/red.mat");
        Assert.Equal([new ModelMaterialSlot("Stone", "materials/red.mat")], import.MaterialSlots);
        Assert.True(import.Changed);
        import.Restore();
        Assert.Equal([new ModelMaterialSlot("Stone", null)], import.MaterialSlots);

        import.SetMaterial("Stone", "materials/red.mat");
        Assert.True(import.Save());
        Landed(editor);
        Assert.Equal(imported, File.GetLastWriteTimeUtc(artifact));
        SceneAsset stone = PrefabOf(editor, Pyramid).Assets.Single(asset => asset.Kind == SceneAssetKind.Material);
        Assert.Equal(("materials/red.mat", editor.Project.Database.IdOf("materials/red.mat"), null), (stone.Path, stone.Guid, stone.Material));
        Assert.DoesNotContain(PrefabOf(editor, Pyramid).Assets, asset => asset.Kind == SceneAssetKind.Image);
        editor.Models.Sync();
        Assert.False(editor.Models.Busy, "current, so nothing is made again");

        import.SetMaterial("Stone", "materials/blue.mat");
        Assert.True(import.Changed, "another file is another change");
        import.Restore();

        import.SetMaterial("Stone", string.Empty);
        Assert.True(import.Save());
        Landed(editor);
        Assert.NotNull(PrefabOf(editor, Pyramid).Assets.Single(asset => asset.Kind == SceneAssetKind.Material).Material);

        import.SetMaterial("Stone", "models/pyramid.gltf");
        Assert.Contains("not a material file", import.Note, StringComparison.Ordinal);
    }

    /// <summary>
    /// Extract Materials writes each material as a material file in a folder beside the model, of the
    /// numbers its prefab draws it with, the image the model carries written out beside it and named
    /// by it; gives each to its material at once; and, done again, writes over nothing.
    /// </summary>
    [Fact]
    public void ExtractMaterialsWritesEachMaterialAndGivesItToIt()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);
        import.Poll();

        Assert.True(import.ExtractMaterials());
        AssetDatabase database = editor.Project.Database;
        Assert.Equal(new RemappedMaterial(database.IdOf("models/materials/Stone.mat"), "models/materials/Stone.mat"), database.MaterialsOf(Pyramid).Of("Stone"));
        Assert.False(import.Changed, "written at once");

        using (JsonDocument stone = JsonDocument.Parse(File.ReadAllText(Path.Combine(Assets, "models", "materials", "Stone.mat"))))
        {
            JsonElement root = stone.RootElement;
            Assert.Equal(("standard", 1), (root.GetProperty("shader").GetString(), root.GetProperty("abyssMaterial").GetInt32()));
            float[] color = [.. root.GetProperty("values").GetProperty("base_color").EnumerateArray().Select(value => value.GetSingle())];
            Color srgb = Color.FromLinear(new System.Numerics.Vector4(0.82f, 0.8f, 0.76f, 1f));
            Assert.Equal([srgb.R, srgb.G, srgb.B, srgb.A], color);
            Assert.Equal(0.75f, root.GetProperty("values").GetProperty("perceptual_roughness").GetSingle(), 5);
            Assert.Equal("models/materials/pyramid_Texture0.png", root.GetProperty("textures").GetProperty("base_color").GetString());
            Assert.Equal(database.IdOf("models/materials/pyramid_Texture0.png").ToString(), root.GetProperty("ids").GetProperty("base_color").GetString());
            Assert.False(root.GetProperty("values").TryGetProperty("tiling", out _), "a texture laid once says nothing of it");
        }

        Assert.True(File.Exists(Path.Combine(Assets, "models", "materials", "pyramid_Texture0.png")));
        Assert.True(database.IdOf("models/materials/Stone.mat").Known);

        Landed(editor);
        Assert.Equal("models/materials/Stone.mat", PrefabOf(editor, Pyramid).Assets.Single(asset => asset.Kind == SceneAssetKind.Material).Path);

        Assert.True(import.ExtractMaterials());
        Assert.True(File.Exists(Path.Combine(Assets, "models", "materials", "Stone 2.mat")));
        Assert.True(File.Exists(Path.Combine(Assets, "models", "materials", "pyramid_Texture0 2.png")));
        Assert.Equal("models/materials/Stone 2.mat", database.MaterialsOf(Pyramid).Of("Stone")?.Path);
    }

    /// <summary>
    /// Extract Materials writes where the model's file moves a material's textures - glTF's
    /// KHR_texture_transform - as the material file's Tiling and Offset.
    /// </summary>
    [Fact]
    public void ExtractMaterialsWritesWhereTheFileMovesItsTextures()
    {
        string source = Path.Combine(Assets, "models", "pyramid.gltf");
        var gltf = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(source))!.AsObject();
        gltf["materials"]![0]!["pbrMetallicRoughness"]!["baseColorTexture"]!["extensions"] =
            System.Text.Json.Nodes.JsonNode.Parse("""{ "KHR_texture_transform": { "scale": [4, 2], "offset": [0.5, 0.25] } }""");
        gltf["extensionsUsed"] = new System.Text.Json.Nodes.JsonArray("KHR_texture_transform");
        File.WriteAllText(source, gltf.ToJsonString());

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);
        import.Poll();

        Assert.True(import.ExtractMaterials());
        using JsonDocument stone = JsonDocument.Parse(File.ReadAllText(Path.Combine(Assets, "models", "materials", "Stone.mat")));
        JsonElement values = stone.RootElement.GetProperty("values");
        Assert.Equal([4f, 2f], values.GetProperty("tiling").EnumerateArray().Select(value => value.GetSingle()));
        Assert.Equal([0.5f, 0.25f], values.GetProperty("offset").EnumerateArray().Select(value => value.GetSingle()));
    }

    /// <summary>
    /// A texture the model's file lays by its second set of texture coordinates - glTF's texCoord 1 - is said so
    /// among the material's facts, and Extract Materials writes it as the material file's UV1 Textures.
    /// </summary>
    [Fact]
    public void ATextureLaidByTheSecondUvSetIsSaidAndExtractedSo()
    {
        string source = Path.Combine(Assets, "models", "pyramid.gltf");
        var gltf = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(source))!.AsObject();
        gltf["materials"]![0]!["pbrMetallicRoughness"]!["baseColorTexture"]!["texCoord"] = 1;
        File.WriteAllText(source, gltf.ToJsonString());

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);
        import.Poll();

        (string _, string image) = Assert.IsType<ModelMaterialFacts>(import.FactsOf("Material0")).Images.Single(each => each.Slot == "Color");
        Assert.EndsWith(", by UV1", image, StringComparison.Ordinal);
        Assert.True(import.ExtractMaterials());
        using JsonDocument stone = JsonDocument.Parse(File.ReadAllText(Path.Combine(Assets, "models", "materials", "Stone.mat")));
        Assert.Equal(["base_color"], stone.RootElement.GetProperty("values").GetProperty("uv1_textures").EnumerateArray().Select(slot => slot.GetString()));
    }

    /// <summary>An OBJ of a crate's side, half of it Wood and half Metal, and the <c>.mtl</c> it names.</summary>
    private void Crate()
    {
        File.WriteAllText(Path.Combine(Assets, "models", "crate.obj"), """
            mtllib crate.mtl
            o Crate
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            vn 0 0 1
            usemtl Wood
            f 1//1 2//1 3//1
            usemtl Metal
            f 1//1 3//1 4//1
            """);
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), """
            newmtl Wood
            Kd 0.8 0.5 0.25

            newmtl Metal
            Kd 0.5 0.5 0.5
            """);
    }

    /// <summary>
    /// An OBJ is imported as a model, a mesh for each material its <c>.mtl</c> names, the
    /// <c>.mtl</c> a file it reads beside it - so an edit of it imports the model again - and lands
    /// as a prefab drawn in what the <c>.mtl</c> says.
    /// </summary>
    [Fact]
    public void AnObjIsImportedWithItsMtl()
    {
        Crate();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj"));
        Assert.Equal("models/crate.mtl", Assert.Single(held.Beside).Path);
        Assert.Equal((2u, 6ul, 2ul), (held.Made.Meshes, held.Made.Vertices, held.Made.Triangles));

        AssetDatabase database = editor.Project.Database;
        SceneDocument prefab = new PrefabFolder(database).Open(database.IdOf("models/crate.obj"), "models/crate.obj", out string why)
            ?? throw new InvalidOperationException(why);
        SceneMaterial wood = prefab.Assets.Single(asset => asset.Name == "Wood").Material!;
        Assert.Equal(Color.FromLinear(new System.Numerics.Vector4(0.8f, 0.5f, 0.25f, 1f)), wood.BaseColor);

        editor.Models.Sync();
        Assert.False(editor.Models.Busy);
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), "newmtl Wood\nKd 0.1 0.2 0.3\n");
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "models", "crate.mtl"), DateTime.UtcNow.AddMinutes(1));
        editor.Models.Sync();
        Assert.True(editor.Models.IsImporting("models/crate.obj"));
    }

    /// <summary>
    /// An OBJ whose <c>.mtl</c> names its wood by a folder of the machine it was made on, the
    /// project's being in another; a small image of it, where <paramref name="wood"/> says, if
    /// anywhere.
    /// </summary>
    private void CrateMadeElsewhere(string? wood)
    {
        Crate();
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), "newmtl Wood\nKd 1 1 1\nmap_Kd ..\\Face\\wood.png\n\nnewmtl Metal\nKd 0.5 0.5 0.5\n");
        if (wood is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Assets, wood))!);
            File.WriteAllBytes(Path.Combine(Assets, wood), Png());
        }
    }

    /// <summary>A PNG of one white pixel.</summary>
    private static byte[] Png() => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/58BAAT/Av+u4U4MAAAAAElFTkSuQmCC");

    /// <summary>The image a model's prefab draws its material named <paramref name="material"/> with: its path, and the identity it names it by.</summary>
    private static (string? Path, AssetGuid Guid) ImageOf(SceneDocument prefab, string material)
    {
        string? key = prefab.Assets.Single(asset => asset.Name == material).Material?.Texture;
        SceneAsset? image = prefab.Assets.SingleOrDefault(asset => asset.Kind == SceneAssetKind.Image && asset.Name == key);
        return (image?.Path, image?.Guid ?? AssetGuid.None);
    }

    /// <summary>
    /// A model that names an image in a folder the project does not have, as one made on another
    /// machine does, is drawn with the project's image of its name nearest it; Extract Materials
    /// writes that image, by its path and its identity, into the material it writes.
    /// </summary>
    [Fact]
    public void AModelsImageNamedInAFolderOfAnotherMachineIsTheProjectsNearestOfItsName()
    {
        CrateMadeElsewhere("textures/wood.png");
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        Assert.Equal(("textures/wood.png", database.IdOf("textures/wood.png")), ImageOf(PrefabOf(editor, "models/crate.obj"), "Wood"));
        Assert.Empty(Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj")).Unfound);

        ImportViewModel import = Inspector(editor, "models/crate.obj");
        import.Poll();
        Assert.True(import.ExtractMaterials());
        using JsonDocument wood = JsonDocument.Parse(File.ReadAllText(Path.Combine(Assets, "models", "materials", "Wood.mat")));
        Assert.Equal("textures/wood.png", wood.RootElement.GetProperty("textures").GetProperty("base_color").GetString());
        Assert.Equal(database.IdOf("textures/wood.png").ToString(), wood.RootElement.GetProperty("ids").GetProperty("base_color").GetString());
    }

    /// <summary>
    /// A model whose image is not in the project is drawn without it, which the cache's record
    /// keeps; the image put in the project after, its prefab is made again with it, its instances
    /// told, and its meshes not imported again.
    /// </summary>
    [Fact]
    public void AModelsImagePutInTheProjectAfterItIsMadeIntoItsPrefab()
    {
        CrateMadeElsewhere(null);
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        var made = new List<AssetGuid>();
        editor.Models.PrefabMade += made.Add;
        Landed(editor);

        AssetDatabase database = editor.Project.Database;
        AssetGuid crate = database.IdOf("models/crate.obj");
        Assert.False(ImageOf(PrefabOf(editor, "models/crate.obj"), "Wood").Guid.Known, "drawn without it");
        Assert.Equal("wood.png", Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj")).Unfound);
        Assert.Single(made, crate);

        // Nothing is made again while it is not there.
        editor.Models.Sync();
        Assert.Single(made, crate);

        Directory.CreateDirectory(Path.Combine(Assets, "art"));
        File.WriteAllBytes(Path.Combine(Assets, "art", "wood.png"), Png());
        database.Refresh();
        editor.Models.Sync();

        Assert.False(editor.Models.Busy, "its meshes not imported again");
        Assert.Equal(2, made.Count(id => id == crate));
        Assert.Equal(("art/wood.png", database.IdOf("art/wood.png")), ImageOf(PrefabOf(editor, "models/crate.obj"), "Wood"));
        Assert.Empty(Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj")).Unfound);
    }

    /// <summary>A gray PNG of four texels, each <paramref name="value"/>.</summary>
    private static byte[] GrayPng(byte value) => PackedTextureTests.Gray(2, value);

    /// <summary>The image a model's prefab draws its material named <paramref name="material"/>'s roughness and metalness with, by its path.</summary>
    private static string? MapOf(SceneDocument prefab, string material)
    {
        string? key = prefab.Assets.Single(asset => asset.Name == material).Material?.MetallicRoughnessTexture;
        return prefab.Assets.SingleOrDefault(asset => asset.Kind == SceneAssetKind.Image && asset.Name == key)?.Path;
    }

    /// <summary>
    /// An OBJ's wood with roughness and metalness maps of its own, <c>map_Pr</c> and <c>map_Pm</c>,
    /// is drawn with the one image its import packs them into, which the model carries, and which its
    /// Inspector says it was packed from. The cache's record keeps the images it was packed from, and
    /// one of them changed imports the model again.
    /// </summary>
    [Fact]
    public void AnObjsMapsArePackedIntoAnImageItCarriesAndAChangedOneImportsItAgain()
    {
        Crate();
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), "newmtl Wood\nKd 1 1 1\nmap_Pr rough.png\nmap_Pm metal.png\n\nnewmtl Metal\nKd 0.5 0.5 0.5\n");
        File.WriteAllBytes(Path.Combine(Assets, "models", "rough.png"), GrayPng(64));
        File.WriteAllBytes(Path.Combine(Assets, "models", "metal.png"), GrayPng(200));
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj"));
        Assert.Equal(["models/metal.png", "models/rough.png"], held.Packed!.Select(image => image.Path).Order(StringComparer.Ordinal));
        ModelDescription described = Assert.IsType<ModelDescription>(editor.Models.DescriptionOf("models/crate.obj"));
        ModelMaterial wood = described.Materials.Single(material => material.Name == "Wood");
        ModelTexture packed = described.Textures[Assert.IsType<int>(wood.MetallicRoughnessTexture)];
        Assert.Equal($"models/crate.obj#{packed.Label}", MapOf(PrefabOf(editor, "models/crate.obj"), "Wood"));

        ImportViewModel import = Inspector(editor, "models/crate.obj");
        import.Poll();
        Assert.Contains(("Metallic Roughness", $"{packed.Label}, packed from rough.png and metal.png"), Assert.IsType<ModelMaterialFacts>(import.FactsOf(wood.Label)).Images);

        editor.Models.Sync();
        Assert.False(editor.Models.Busy);
        File.WriteAllBytes(Path.Combine(Assets, "models", "rough.png"), GrayPng(10));
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "models", "rough.png"), DateTime.UtcNow.AddMinutes(1));
        editor.Models.Sync();
        Assert.True(editor.Models.IsImporting("models/crate.obj"));
    }

    /// <summary>
    /// A map an OBJ names in a folder of another machine is the project's image of its name nearest
    /// the model, which its import packs. One the project lacks is not packed, and the wood is drawn
    /// with its own roughness; put in the project after, the model is imported again, packing it.
    /// </summary>
    [Fact]
    public void AMapPutInTheProjectAfterItsModelIsImportedImportsItAgain()
    {
        Crate();
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), "newmtl Wood\nKd 1 1 1\nPr 0.5\nmap_Pr ..\\Face\\rough.png\n\nnewmtl Metal\nKd 0.5 0.5 0.5\n");
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        Assert.Null(MapOf(PrefabOf(editor, "models/crate.obj"), "Wood"));
        Assert.Equal("rough.png", Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj")).Unfound);
        editor.Models.Sync();
        Assert.False(editor.Models.Busy, "nothing imported again while it is not there");

        Directory.CreateDirectory(Path.Combine(Assets, "art"));
        File.WriteAllBytes(Path.Combine(Assets, "art", "rough.png"), GrayPng(64));
        editor.Project.Database.Refresh();
        editor.Models.Sync();
        Assert.True(editor.Models.IsImporting("models/crate.obj"));

        Landed(editor);
        Assert.StartsWith("models/crate.obj#", MapOf(PrefabOf(editor, "models/crate.obj"), "Wood"), StringComparison.Ordinal);
        Assert.Equal("art/rough.png", Assert.Single(Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj")).Packed!).Path);
    }

    /// <summary>
    /// A build for a phone imports the image an OBJ's maps are packed into for its GPUs, beside where
    /// its mesh would be; built again, it is kept as it is, and imported again only once an image
    /// its maps are packed from changes.
    /// </summary>
    [Fact]
    public void APhoneImportsAPackedImageAgainOnlyOnceAMapChanges()
    {
        Crate();
        File.WriteAllText(Path.Combine(Assets, "models", "crate.mtl"), "newmtl Wood\nKd 1 1 1\nmap_Pr rough.png\nmap_Pm metal.png\n\nnewmtl Metal\nKd 0.5 0.5 0.5\n");
        File.WriteAllBytes(Path.Combine(Assets, "models", "rough.png"), GrayPng(64));
        File.WriteAllBytes(Path.Combine(Assets, "models", "metal.png"), GrayPng(200));
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported("models/crate.obj"));
        ModelDescription described = Assert.IsType<ModelDescription>(editor.Models.DescriptionOf("models/crate.obj"));
        string label = described.Textures.Single(texture => texture.PackedFrom.Count > 0).Label;
        PlatformTextures phone = editor.Textures.For(TexturePlatform.Android);
        AssetGuid id = editor.Project.Database.IdOf("models/crate.obj");
        string source = Path.Combine(Assets, "models", "crate.obj");

        string packed = ModelImporter.TextureOf(phone.ImportModelTextures(id, source, Assets, held.Packed), label);
        DateTime first = File.GetLastWriteTimeUtc(packed);
        phone.ImportModelTextures(id, source, Assets, held.Packed);
        Assert.Equal(first, File.GetLastWriteTimeUtc(packed));

        File.WriteAllBytes(Path.Combine(Assets, "models", "rough.png"), GrayPng(10));
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "models", "rough.png"), DateTime.UtcNow.AddMinutes(1));
        phone.ImportModelTextures(id, source, Assets, held.Packed);
        Assert.NotEqual(first, File.GetLastWriteTimeUtc(packed));
    }

    /// <summary>
    /// An OBJ whose <c>mtllib</c> names a file that is not there reads the <c>.mtl</c> of its own
    /// name, as ufbx does; one with neither reads none.
    /// </summary>
    [Fact]
    public void AnObjsMtlIsTheOneItNamesOrOneOfItsOwnName()
    {
        Crate();
        Assert.Equal("models/crate.mtl", ModelCache.LibraryOf(Assets, "models/crate.obj"));

        File.Move(Path.Combine(Assets, "models", "crate.mtl"), Path.Combine(Assets, "models", "other.mtl"));
        Assert.Null(ModelCache.LibraryOf(Assets, "models/crate.obj"));
        File.WriteAllText(Path.Combine(Assets, "models", "crate.obj"), File.ReadAllText(Path.Combine(Assets, "models", "crate.obj")).Replace("crate.mtl", "other.mtl", StringComparison.Ordinal));
        Assert.Equal("models/other.mtl", ModelCache.LibraryOf(Assets, "models/crate.obj"));

        File.WriteAllText(Path.Combine(Assets, "models", "crate.obj"), File.ReadAllText(Path.Combine(Assets, "models", "crate.obj")).Replace("other.mtl", "gone.mtl", StringComparison.Ordinal));
        File.Copy(Path.Combine(Assets, "models", "other.mtl"), Path.Combine(Assets, "models", "crate.mtl"));
        Assert.Equal("models/crate.mtl", ModelCache.LibraryOf(Assets, "models/crate.obj"));
        Assert.Equal(["models/crate.mtl"], ModelCache.BesideOf(Assets, "models/crate.obj"));
    }

    /// <summary>
    /// An FBX is a model of the Project panel and is imported as one, upright in meters: its prefab
    /// is its nodes under a root named after the file.
    /// </summary>
    [Fact]
    public void AnFbxIsImportedAsAModel()
    {
        Assert.Equal(AssetFlavor.Model, AssetShelf.FlavorOf("models/quad.FBX"));
        Assert.Equal(AssetFlavor.Model, AssetShelf.FlavorOf("models/crate.obj"));
        File.WriteAllText(Path.Combine(Assets, "models", "quad.fbx"), Fbx);
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported("models/quad.fbx"));
        Assert.Equal((1u, 4ul, 2ul), (held.Made.Meshes, held.Made.Vertices, held.Made.Triangles));
        Assert.Empty(held.Beside);

        AssetDatabase database = editor.Project.Database;
        SceneDocument prefab = new PrefabFolder(database).Open(database.IdOf("models/quad.fbx"), "models/quad.fbx", out string why)
            ?? throw new InvalidOperationException(why);
        Assert.Equal(["quad", "Quad"], prefab.Entities.Select(entity => entity.Name));
    }

    /// <summary>An FBX as an exporter writes one as text: +Z up in centimeters, a node two meters up with a one-meter square under it.</summary>
    private const string Fbx = """
        ; FBX 7.4.0 project file
        FBXHeaderExtension:  {
        	FBXHeaderVersion: 1003
        	FBXVersion: 7400
        }
        GlobalSettings:  {
        	Version: 1000
        	Properties70:  {
        		P: "UpAxis", "int", "Integer", "",2
        		P: "UpAxisSign", "int", "Integer", "",1
        		P: "FrontAxis", "int", "Integer", "",1
        		P: "FrontAxisSign", "int", "Integer", "",-1
        		P: "CoordAxis", "int", "Integer", "",0
        		P: "CoordAxisSign", "int", "Integer", "",1
        		P: "UnitScaleFactor", "double", "Number", "",1
        	}
        }
        Objects:  {
        	Geometry: 1000, "Geometry::Quad", "Mesh" {
        		Vertices: *12 {
        			a: 0,0,0,100,0,0,100,0,100,0,0,100
        		}
        		PolygonVertexIndex: *4 {
        			a: 0,1,2,-4
        		}
        	}
        	Model: 2000, "Model::Parent", "Null" {
        		Properties70:  {
        			P: "Lcl Translation", "Lcl Translation", "", "A",0,0,200
        		}
        	}
        	Model: 2001, "Model::Quad", "Mesh" {
        	}
        }
        Connections:  {
        	C: "OO",2000,0
        	C: "OO",2001,2000
        	C: "OO",1000,2001
        }
        """;

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posts { get; private set; }

        public void Post(Action<World> work)
        {
            Posts++;
            work(world);
        }
    }

    /// <summary>
    /// A package's model is imported as the game's are, read in its package's folder into the game's
    /// cache, where it is held by its path in the package, and its meshes loaded by its name.
    /// </summary>
    [Fact]
    public void APackagesModelIsImportedFromItsFolder()
    {
        string package = Path.Combine(_game, GamePackages.FolderName, "acme.demo");
        Directory.CreateDirectory(Path.Combine(package, "assets", "models"));
        File.WriteAllText(Path.Combine(package, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.0.0" }""");
        File.Copy(Source, Path.Combine(package, "assets", "models", "rock.gltf"));
        const string Rock = "acme.demo://models/rock.gltf";

        using World world = Project();
        GamePackages.PutInto(world, _game);
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        CachedModel held = Assert.IsType<CachedModel>(editor.Models.Imported(Rock));
        Assert.Equal("models/rock.gltf", held.Source);
        Assert.EndsWith(editor.Project.Database.IdOf(Rock) + ModelImporter.Extension, editor.Models.ArtifactOf(Rock), StringComparison.Ordinal);
        MeshId mesh = world.LoadMesh(Rock + "#Mesh0/Primitive0");
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(mesh)));
    }
}
