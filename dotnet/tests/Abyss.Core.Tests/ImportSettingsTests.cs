using System.Runtime.InteropServices;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// How a file says it should be read, and the sidecar that says it.
/// </summary>
/// <remarks>
/// <b>The claim these exist to hold down is that nothing changes for a file nobody configured.</b>
/// A settings mechanism that quietly alters how untouched assets load is one nobody can adopt
/// halfway, so several of these check the absence of an effect rather than its presence.
/// </remarks>
public sealed class ImportSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"abyss-import-{Guid.NewGuid():N}");

    public ImportSettingsTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    private void Write(string relative, string contents = "x")
    {
        string full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
    }

    private string Sidecar(string relative) =>
        File.ReadAllText(
            Path.Combine(_root, (relative + ".abyss").Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>The struct is the hundred bytes the ABI names, in the order it names them.</summary>
    /// <remarks>
    /// Read as twenty-five <c>uint</c>s rather than asserted field by field, because twenty-five
    /// numbers in an order is exactly what the engine receives - the same check its own test makes
    /// from the other side.
    /// </remarks>
    [Fact]
    public void ImportSettingsAreTheSizeTheAbiNames()
    {
        Assert.Equal(100, Marshal.SizeOf<ImportSettings>());

        ImportSettings settings = new(
            ImportAxes.Convert,
            ImportColor.Linear,
            ImportFilter.Point,
            ImportWrap.Mirror,
            ImportMipmaps.Off,
            ImportMipFilter.Kaiser,
            512,
            8,
            ImportTextureType.SingleChannel,
            ImportCompression.HighQuality,
            ImportSettings.ScaleOf(0.5f),
            ImportIndexFormat.UInt32,
            ImportNormals.Calculate,
            ImportSettings.SmoothingOf(30),
            ImportTangents.None,
            PreserveHierarchy: 1,
            BlendShapes: ImportSettings.LeaveOutBlendShapes,
            BlendShapeNormals: ImportShapeNormals.Calculate,
            CastShadows: ImportSettings.Off,
            ReceiveShadows: 1,
            ImportCameras: ImportSettings.Off,
            Shape: ImportShape.Volume,
            Columns: 16,
            Rows: 8,
            WrapV: ImportWrap.Clamp);

        ReadOnlySpan<uint> words = MemoryMarshal.Cast<ImportSettings, uint>(
            MemoryMarshal.CreateReadOnlySpan(ref settings, 1));

        Assert.Equal<uint[]>([1, 2, 1, 3, 2, 2, 512, 8, 3, 4, BitConverter.SingleToUInt32Bits(0.5f), 2, 2, 31, 3, 1, 2, 2, 2, 1, 2, 1, 16, 8, 1], words.ToArray());
    }

    /// <summary>
    /// A model's scale is held as its float's bits and its smoothing angle one more than its
    /// degrees, so that zero in each is nothing said - one and 60 degrees - and 0 degrees can still be said.
    /// </summary>
    [Fact]
    public void AModelsNumbersAreHeldSoThatZeroSaysNothing()
    {
        Assert.Equal(0u, ImportSettings.ScaleOf(1f));
        Assert.Equal(1f, ImportSettings.NothingSaid.ScaleFactor);
        Assert.Equal(0.01f, (ImportSettings.NothingSaid with { Scale = ImportSettings.ScaleOf(0.01f) }).ScaleFactor);

        Assert.Equal(0u, ImportSettings.SmoothingOf(60));
        Assert.Equal(60u, ImportSettings.NothingSaid.SmoothingDegrees);
        Assert.Equal(1u, ImportSettings.SmoothingOf(0));
        Assert.Equal(0u, (ImportSettings.NothingSaid with { SmoothingAngle = 1 }).SmoothingDegrees);
        Assert.Equal(180u, (ImportSettings.NothingSaid with { SmoothingAngle = ImportSettings.SmoothingOf(180) }).SmoothingDegrees);
    }

    /// <summary>
    /// The settings that change a model's meshes: what nothing said is equals the same said
    /// outright, an image's settings are none of them, and the angle only while normals are made.
    /// </summary>
    [Fact]
    public void MeshesAreTheSettingsThatChangeAModel()
    {
        ImportSettings plain = ImportSettings.NothingSaid;
        ImportSettings said = plain with
        {
            Scale = BitConverter.SingleToUInt32Bits(1f),
            Normals = ImportNormals.Import,
            SmoothingAngle = 61,
            Tangents = ImportTangents.Import,
        };

        Assert.Equal(plain.MeshSettings(), said.MeshSettings());
        Assert.Equal(plain.MeshSettings(), (plain with { Filter = ImportFilter.Point, MaxSize = 512 }).MeshSettings());
        Assert.Equal(
            (plain with { Normals = ImportNormals.None }).MeshSettings(),
            (plain with { Normals = ImportNormals.None, SmoothingAngle = 31 }).MeshSettings());

        Assert.NotEqual(plain.MeshSettings(), (plain with { SmoothingAngle = 31 }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { Axes = ImportAxes.Convert }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { Scale = ImportSettings.ScaleOf(2f) }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { IndexFormat = ImportIndexFormat.UInt16 }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { Normals = ImportNormals.Calculate }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { Tangents = ImportTangents.Calculate }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { BlendShapes = ImportSettings.LeaveOutBlendShapes }).MeshSettings());
        Assert.Equal(plain.MeshSettings(), (plain with { BlendShapes = 1 }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { BlendShapeNormals = ImportShapeNormals.Calculate }).MeshSettings());
        Assert.Equal(plain.MeshSettings(), (plain with { BlendShapeNormals = ImportShapeNormals.Import }).MeshSettings());
        Assert.NotEqual(plain.MeshSettings(), (plain with { ImportCameras = ImportSettings.Off }).MeshSettings());

        // Shadows are its prefab's, not its meshes', but a model's all the same.
        Assert.Equal(plain.MeshSettings(), (plain with { CastShadows = ImportSettings.Off, ReceiveShadows = ImportSettings.Off }).MeshSettings());
        Assert.True((ImportSettings.NothingSaid with { CastShadows = ImportSettings.Off }).TouchesModels);
        Assert.False((ImportSettings.NothingSaid with { ReceiveShadows = ImportSettings.Off }).TouchesImages);
        Assert.Equal(
            (plain with { BlendShapes = ImportSettings.LeaveOutBlendShapes }).MeshSettings(),
            (plain with { BlendShapes = ImportSettings.LeaveOutBlendShapes, BlendShapeNormals = ImportShapeNormals.None }).MeshSettings());
    }

    /// <summary>A model's settings are written in words and numbers a person can read, and read back.</summary>
    [Fact]
    public void AModelsSettingsAreWrittenInWords()
    {
        Write("models/pyramid.gltf");

        var settings = new ImportSettings(
            ImportAxes.Convert,
            default,
            default,
            default,
            Scale: ImportSettings.ScaleOf(0.01f),
            IndexFormat: ImportIndexFormat.UInt32,
            Normals: ImportNormals.Calculate,
            SmoothingAngle: ImportSettings.SmoothingOf(0),
            Tangents: ImportTangents.None,
            BlendShapes: ImportSettings.LeaveOutBlendShapes,
            BlendShapeNormals: ImportShapeNormals.Calculate,
            CastShadows: ImportSettings.Off,
            ReceiveShadows: ImportSettings.Off,
            ImportCameras: ImportSettings.Off);
        AssetDatabase.Open(_root).Set("models/pyramid.gltf", settings);

        using JsonDocument read = JsonDocument.Parse(Sidecar("models/pyramid.gltf"));
        JsonElement import = read.RootElement.GetProperty("import");
        Assert.Equal("convert", import.GetProperty("axes").GetString());
        Assert.Equal(0.01, import.GetProperty("scale").GetDouble(), 6);
        Assert.Equal("uint32", import.GetProperty("indexFormat").GetString());
        Assert.Equal("calculate", import.GetProperty("normals").GetString());
        Assert.Equal(0, import.GetProperty("smoothingAngle").GetInt32());
        Assert.Equal("none", import.GetProperty("tangents").GetString());
        Assert.False(import.GetProperty("importBlendShapes").GetBoolean());
        Assert.Equal("calculate", import.GetProperty("blendShapeNormals").GetString());
        Assert.False(import.GetProperty("castShadows").GetBoolean());
        Assert.False(import.GetProperty("receiveShadows").GetBoolean());
        Assert.False(import.GetProperty("importCameras").GetBoolean());
        Assert.Equal(settings, AssetDatabase.Open(_root).SettingsOf("models/pyramid.gltf"));
        Assert.False(settings.ImportsBlendShapes);

        // Imported, as nothing said, it is not written.
        AssetDatabase.Open(_root).Set("models/pyramid.gltf", settings with { BlendShapes = 0, BlendShapeNormals = ImportShapeNormals.Default, CastShadows = 0, ReceiveShadows = 0, ImportCameras = 0 });
        using JsonDocument again = JsonDocument.Parse(Sidecar("models/pyramid.gltf"));
        Assert.False(again.RootElement.GetProperty("import").TryGetProperty("importBlendShapes", out _));
        Assert.False(again.RootElement.GetProperty("import").TryGetProperty("blendShapeNormals", out _));
        Assert.False(again.RootElement.GetProperty("import").TryGetProperty("castShadows", out _));
        Assert.False(again.RootElement.GetProperty("import").TryGetProperty("importCameras", out _));
    }

    /// <summary>
    /// A model's clip settings go in its import block beside its numbers: the clips left out, and
    /// the names of those that loop; read back as they were, kept as its other settings and its
    /// address are written, and by a copy of it; and what is not them is a note and the defaults.
    /// </summary>
    [Fact]
    public void AModelsClipSettingsAreWrittenBesideItsOtherSettings()
    {
        Write("models/fox.glb");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Equal(ClipSettings.Default, database.ClipsOf("models/fox.glb#Walk"));

        var clips = new ClipSettings(false, ["Run", "Walk"]);
        Assert.True(database.Set("models/fox.glb", ImportSettings.NothingSaid, clips));
        using (JsonDocument read = JsonDocument.Parse(Sidecar("models/fox.glb")))
        {
            JsonElement import = read.RootElement.GetProperty("import");
            Assert.False(import.GetProperty("importAnimation").GetBoolean());
            Assert.Equal(["Run", "Walk"], import.GetProperty("loop").EnumerateArray().Select(name => name.GetString()));
        }

        Assert.Equal(clips, AssetDatabase.Open(_root).ClipsOf("models/fox.glb"));

        // Kept through the other settings written, and an address given.
        Assert.True(database.Set("models/fox.glb", ImportSettings.NothingSaid with { Scale = ImportSettings.ScaleOf(0.01f) }));
        Assert.True(database.SetAddress("models/fox.glb", new AssetAddress("fox", [])));
        AssetDatabase again = AssetDatabase.Open(_root);
        Assert.Equal(clips, again.ClipsOf("models/fox.glb"));
        Assert.Equal(0.01f, again.SettingsOf("models/fox.glb").ScaleFactor, 6);

        Write("models/copy.glb");
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "models", "fox.glb"), Path.Combine(_root, "models", "copy.glb")));
        Assert.Equal(clips, AssetDatabase.Open(_root).ClipsOf("models/copy.glb"));

        // Back to the defaults, the import block says nothing of them.
        Assert.True(again.Set("models/fox.glb", ImportSettings.NothingSaid, ClipSettings.Default));
        Assert.False(Sidecar("models/fox.glb").Contains("loop", StringComparison.Ordinal));

        Write("models/odd.glb");
        File.WriteAllText(Path.Combine(_root, "models", "odd.glb" + AssetDatabase.Sidecar), """{ "version": 1, "guid": "0123456789abcdef0123456789abcdef", "import": { "importAnimation": "no", "loop": "Walk" } }""");
        AssetDatabase odd = AssetDatabase.Open(_root);
        Assert.Equal(ClipSettings.Default, odd.ClipsOf("models/odd.glb"));
        Assert.Contains(odd.Notes, note => note.Contains("importAnimation", StringComparison.Ordinal));
        Assert.Contains(odd.Notes, note => note.Contains("lists the clips that loop", StringComparison.Ordinal));
    }

    /// <summary>
    /// The model whose skeleton a model's clips are for goes in its import block by its identity, read
    /// back as it was beside its loops; the import is not told of it, so a clip file given a skeleton
    /// alone is imported as it was; and given back its own, the block says nothing of it.
    /// </summary>
    [Fact]
    public void AModelsSkeletonIsWrittenBesideItsClips()
    {
        Write("models/idle.fbx");
        AssetDatabase database = AssetDatabase.Open(_root);
        var rig = new AssetGuid(Guid.NewGuid());

        var clips = ClipSettings.Default with { Skeleton = rig };
        Assert.False(clips.SaysNothing);
        Assert.Null(clips.ToJson());
        Assert.True(database.Set("models/idle.fbx", ImportSettings.NothingSaid, clips));
        using (JsonDocument read = JsonDocument.Parse(Sidecar("models/idle.fbx")))
        {
            Assert.Equal(rig.ToString(), read.RootElement.GetProperty("import").GetProperty("skeleton").GetString());
        }

        Assert.Equal(clips, AssetDatabase.Open(_root).ClipsOf("models/idle.fbx"));

        var looped = new ClipSettings(true, ["Idle"]) { Skeleton = rig };
        Assert.NotEqual(clips, looped with { Skeleton = AssetGuid.None });
        Assert.Equal(new ClipSettings(true, ["Idle"]).ToJson(), looped.ToJson());
        Assert.True(database.Set("models/idle.fbx", ImportSettings.NothingSaid, looped));
        Assert.Equal(looped, AssetDatabase.Open(_root).ClipsOf("models/idle.fbx"));

        Assert.True(database.Set("models/idle.fbx", ImportSettings.NothingSaid, ClipSettings.Default));
        Assert.False(Sidecar("models/idle.fbx").Contains("skeleton", StringComparison.Ordinal));
    }

    /// <summary>
    /// What a model's materials are drawn as goes in its import block too, each by its name, the
    /// file by its identity and path; read back as it was, kept as its other settings, its clips and
    /// its address are written, and by a copy of it; and what is not one is a note and left out.
    /// </summary>
    [Fact]
    public void AModelsMaterialsAreWrittenBesideItsOtherSettings()
    {
        Write("models/battler.fbx");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Equal(MaterialRemap.None, database.MaterialsOf("models/battler.fbx#Mesh0/Primitive0"));

        var body = new RemappedMaterial(new AssetGuid(Guid.NewGuid()), "materials/body.mat");
        MaterialRemap materials = MaterialRemap.None.With("Body", body).With("Wings", new RemappedMaterial(new AssetGuid(Guid.NewGuid()), "materials/wings.mat"));
        Assert.True(database.Set("models/battler.fbx", ImportSettings.NothingSaid, ClipSettings.Default, materials));
        using (JsonDocument read = JsonDocument.Parse(Sidecar("models/battler.fbx")))
        {
            JsonElement written = read.RootElement.GetProperty("import").GetProperty("materials").GetProperty("Body");
            Assert.Equal((body.Guid.ToString(), body.Path), (written.GetProperty("guid").GetString(), written.GetProperty("path").GetString()));
        }

        Assert.Equal(materials, AssetDatabase.Open(_root).MaterialsOf("models/battler.fbx"));

        // Kept through the other settings written, its clips, and an address given.
        Assert.True(database.Set("models/battler.fbx", ImportSettings.NothingSaid with { Scale = ImportSettings.ScaleOf(10f) }));
        Assert.True(database.Set("models/battler.fbx", ImportSettings.NothingSaid, new ClipSettings(false, [])));
        Assert.True(database.SetAddress("models/battler.fbx", new AssetAddress("battler", [])));
        Assert.Equal(materials, AssetDatabase.Open(_root).MaterialsOf("models/battler.fbx"));

        Write("models/copy.fbx");
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "models", "battler.fbx"), Path.Combine(_root, "models", "copy.fbx")));
        Assert.Equal(materials, AssetDatabase.Open(_root).MaterialsOf("models/copy.fbx"));

        // Each given back its own, the import block says nothing of them.
        Assert.True(database.Set("models/battler.fbx", ImportSettings.NothingSaid, ClipSettings.Default, materials.With("Body", null).With("Wings", null)));
        Assert.False(Sidecar("models/battler.fbx").Contains("materials", StringComparison.Ordinal));

        Write("models/odd.fbx");
        File.WriteAllText(Path.Combine(_root, "models", "odd.fbx" + AssetDatabase.Sidecar), """{ "version": 1, "guid": "0123456789abcdef0123456789abcdef", "import": { "materials": { "Body": "body.mat", "Wings": { "guid": "fedcba9876543210fedcba9876543210", "path": "wings.mat" } } } }""");
        AssetDatabase odd = AssetDatabase.Open(_root);
        Assert.Equal(["Wings"], odd.MaterialsOf("models/odd.fbx").Materials.Keys);
        Assert.Contains(odd.Notes, note => note.Contains("'Body'", StringComparison.Ordinal));
    }

    /// <summary>A scale or an angle a sidecar gives that is not one is a note, and nothing said.</summary>
    [Fact]
    public void AModelsNumbersOutOfRangeAreNotes()
    {
        Write("models/pyramid.gltf");
        File.WriteAllText(
            Path.Combine(_root, "models", "pyramid.gltf.abyss"),
            """{"version":1,"guid":"6d33cf113bfc4cd183855291b38be3c0","import":{"scale":-2,"smoothingAngle":200,"normals":"calculate"}}""");

        AssetDatabase database = AssetDatabase.Open(_root);
        ImportSettings read = database.SettingsOf("models/pyramid.gltf");

        Assert.Equal(new ImportSettings(default, default, default, default, Normals: ImportNormals.Calculate), read);
        Assert.Contains(database.Notes, note => note.Contains("scale of -2", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("smoothingAngle of 200", StringComparison.Ordinal));
    }

    /// <summary>Nothing said is the default, and says nothing about anything.</summary>
    [Fact]
    public void NothingSaidIsTheDefault()
    {
        ImportSettings nothing = ImportSettings.NothingSaid;

        Assert.Equal(default, nothing);
        Assert.True(nothing.SaysNothing);
        Assert.False(nothing.TouchesModels);
        Assert.False(nothing.TouchesImages);
    }

    /// <summary>Each setting knows which kind of file it has anything to do with.</summary>
    [Fact]
    public void EachSettingKnowsWhatItIsAbout()
    {
        var model = new ImportSettings(ImportAxes.Convert, default, default, default);
        Assert.True(model.TouchesModels);
        Assert.False(model.TouchesImages);

        var smoothed = new ImportSettings(default, default, default, default, Normals: ImportNormals.Calculate, SmoothingAngle: 31);
        Assert.True(smoothed.TouchesModels);
        Assert.False(smoothed.TouchesImages);

        // The prefab's, which is a model's, and none of its meshes'.
        var kept = new ImportSettings(default, default, default, default, PreserveHierarchy: 1);
        Assert.True(kept.TouchesModels);
        Assert.False(kept.TouchesImages);
        Assert.Equal(default, kept.MeshSettings());

        var image = new ImportSettings(default, default, ImportFilter.Point, default);
        Assert.False(image.TouchesModels);
        Assert.True(image.TouchesImages);
    }

    /// <summary>Settings written down come back, from a database that has never seen them.</summary>
    [Fact]
    public void SettingsSurviveBeingWrittenDown()
    {
        Write("textures/checker.png");

        AssetDatabase writing = AssetDatabase.Open(_root);
        var wanted = new ImportSettings(
            ImportAxes.AsFile,
            ImportColor.Linear,
            ImportFilter.Point,
            ImportWrap.Repeat);

        Assert.True(writing.Set("textures/checker.png", wanted));
        Assert.Equal(wanted, writing.SettingsOf("textures/checker.png"));

        AssetDatabase reading = AssetDatabase.Open(_root);
        Assert.Equal(wanted, reading.SettingsOf("textures/checker.png"));
    }

    /// <summary>Writing settings does not cost the file the identity it already had.</summary>
    /// <remarks>
    /// The whole sidecar is rewritten, so this is the test that stops a texture somebody adjusted
    /// from vanishing out of every scene that used it.
    /// </remarks>
    [Fact]
    public void WritingSettingsKeepsTheIdentity()
    {
        Write("textures/checker.png");

        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid before = database.IdOf("textures/checker.png");
        Assert.True(before.Known);

        database.Set(
            "textures/checker.png",
            new ImportSettings(default, default, ImportFilter.Point, default));

        Assert.Equal(before, database.IdOf("textures/checker.png"));
        Assert.Equal(before, AssetDatabase.Open(_root).IdOf("textures/checker.png"));
    }

    /// <summary>
    /// The sidecar holds words, which is the scene format's founding rule applied to this file.
    /// </summary>
    /// <remarks>
    /// <b>A file may not contain a number that only means something in the process that wrote
    /// it.</b> <c>"filter": 1</c> is exactly that number: it survives neither the enum being
    /// renumbered nor a person reading the file.
    /// </remarks>
    [Fact]
    public void TheSidecarHoldsWordsRatherThanNumbers()
    {
        Write("textures/checker.png");

        AssetDatabase database = AssetDatabase.Open(_root);
        database.Set(
            "textures/checker.png",
            new ImportSettings(default, ImportColor.Linear, ImportFilter.Point, default));

        string written = Sidecar("textures/checker.png");

        Assert.Contains("\"filter\": \"point\"", written, StringComparison.Ordinal);
        Assert.Contains("\"color\": \"linear\"", written, StringComparison.Ordinal);

        // And the settings that say nothing are not in the file at all, so a diff shows only what
        // somebody actually chose.
        Assert.DoesNotContain("\"wrap\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("\"wrapV\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("\"axes\"", written, StringComparison.Ordinal);
    }

    /// <summary>Saying nothing again takes the import block back out.</summary>
    [Fact]
    public void SettingEverythingBackRemovesTheBlock()
    {
        Write("textures/checker.png");

        AssetDatabase database = AssetDatabase.Open(_root);
        database.Set(
            "textures/checker.png",
            new ImportSettings(default, default, ImportFilter.Point, default));

        Assert.True(database.Set("textures/checker.png", ImportSettings.NothingSaid));

        Assert.DoesNotContain("import", Sidecar("textures/checker.png"), StringComparison.Ordinal);
        Assert.True(database.SettingsOf("textures/checker.png").SaysNothing);
    }

    /// <summary>A sidecar that says only an identity keeps it and reports that nothing was said.</summary>
    /// <remarks>
    /// <b>And is not rewritten on the way past.</b> A scan that edits every file it looks at is a
    /// scan nobody can run against a project they do not own.
    /// </remarks>
    [Fact]
    public void ASidecarOfAnIdentityAloneSaysNothingAndIsLeftAlone()
    {
        Write("models/pyramid.gltf");
        const string said = """{ "version": 1, "guid": "0123456789abcdef0123456789abcdef" }""";
        Write("models/pyramid.gltf.abyss", said);

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Empty(database.Notes);
        Assert.Equal(
            AssetGuid.Parse("0123456789abcdef0123456789abcdef"),
            database.IdOf("models/pyramid.gltf"));
        Assert.True(database.SettingsOf("models/pyramid.gltf").SaysNothing);
        Assert.Equal(said, Sidecar("models/pyramid.gltf"));
    }

    /// <summary>
    /// A setting this build does not know costs that setting and nothing else.
    /// </summary>
    /// <remarks>
    /// The cost of opening a newer project in an older build should be one texture filtered as the
    /// older build knows how, not a file with no identity and a scene that will not load.
    /// </remarks>
    [Fact]
    public void ASettingFromTheFutureIsNotedAndSkipped()
    {
        Write("textures/checker.png");
        Write(
            "textures/checker.png.abyss",
            """
            {
              "version": 1,
              "guid": "0123456789abcdef0123456789abcdef",
              "import": { "filter": "anisotropic", "color": "linear" }
            }
            """);

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.True(database.IdOf("textures/checker.png").Known);
        Assert.Contains(
            database.Notes,
            note => note.Contains("anisotropic", StringComparison.Ordinal));

        ImportSettings read = database.SettingsOf("textures/checker.png");
        Assert.Equal(ImportFilter.Default, read.Filter);
        Assert.Equal(ImportColor.Linear, read.Color);
    }

    /// <summary>Settings belong to the file, so the sub-asset label is ignored.</summary>
    /// <remarks>
    /// <c>x.gltf#Mesh0/Primitive0</c> and <c>x.gltf#Material0</c> are two loads of one file. Bevy
    /// deduplicates the underlying load by path, so if those two answered differently about how to
    /// read the file, whichever ran first would silently win.
    /// </remarks>
    [Fact]
    public void SettingsAreTheFilesRatherThanTheLabels()
    {
        Write("models/pyramid.gltf");

        AssetDatabase database = AssetDatabase.Open(_root);
        var converting = new ImportSettings(ImportAxes.Convert, default, default, default);

        database.Set("models/pyramid.gltf", converting);

        Assert.Equal(converting, database.SettingsOf("models/pyramid.gltf#Meshes/Pyramid"));
        Assert.Equal(converting, database.SettingsOf("models/pyramid.gltf#Materials/Stone"));
    }

    /// <summary>A file the project does not have is a note rather than an exception.</summary>
    [Fact]
    public void SettingsForAFileThatIsNotThereAreRefused()
    {
        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.False(
            database.Set("textures/absent.png", new ImportSettings(ImportAxes.Convert, default, default, default)));
        Assert.Contains(database.Notes, note => note.Contains("absent.png", StringComparison.Ordinal));
    }

    /// <summary>A project with no folder behind it answers "nothing said" and writes nothing.</summary>
    [Fact]
    public void AnEmptyDatabaseSaysNothingAboutAnything()
    {
        Assert.True(AssetDatabase.Empty.SettingsOf("textures/checker.png").SaysNothing);
        Assert.False(AssetDatabase.Empty.Set("textures/checker.png", default));
    }

    /// <summary>The words in the file are the words the enums are named with.</summary>
    /// <remarks>
    /// Written down as a test because the sidecar is a format: a rename that looked harmless would
    /// otherwise silently stop reading every project already on disk.
    /// </remarks>
    [Fact]
    public void TheWordsInTheFileAreTheOnesTheEngineNames()
    {
        Write("textures/checker.png");

        var settings = new ImportSettings(
            ImportAxes.Convert,
            ImportColor.Srgb,
            ImportFilter.Trilinear,
            ImportWrap.Mirror,
            ImportMipmaps.Off,
            ImportMipFilter.Kaiser,
            512,
            8,
            ImportTextureType.NormalMap,
            ImportCompression.Uncompressed,
            WrapV: ImportWrap.Repeat);
        AssetDatabase.Open(_root).Set("textures/checker.png", settings);

        using JsonDocument read = JsonDocument.Parse(Sidecar("textures/checker.png"));
        Assert.Equal(AssetDatabase.SidecarVersion, read.RootElement.GetProperty("version").GetInt32());
        JsonElement import = read.RootElement.GetProperty("import");

        Assert.Equal("convert", import.GetProperty("axes").GetString());
        Assert.Equal("srgb", import.GetProperty("color").GetString());
        Assert.Equal("trilinear", import.GetProperty("filter").GetString());
        Assert.Equal("mirror", import.GetProperty("wrap").GetString());
        Assert.Equal("repeat", import.GetProperty("wrapV").GetString());
        Assert.Equal("off", import.GetProperty("mipmaps").GetString());
        Assert.Equal("kaiser", import.GetProperty("mipFilter").GetString());
        Assert.Equal(512, import.GetProperty("maxSize").GetInt32());
        Assert.Equal(8, import.GetProperty("aniso").GetInt32());
        Assert.Equal("normalmap", import.GetProperty("type").GetString());
        Assert.Equal("uncompressed", import.GetProperty("compression").GetString());
        Assert.Equal(settings, AssetDatabase.Open(_root).SettingsOf("textures/checker.png"));
    }

    /// <summary>
    /// Settings say themselves in words, as a log line or a failed test prints them - without
    /// asking themselves for ever what made their pixels, which a property returning settings did.
    /// </summary>
    [Fact]
    public void SettingsSayThemselves()
    {
        string said = new ImportSettings(default, ImportColor.Linear, ImportFilter.Point, default, MaxSize: 512).ToString();

        Assert.Contains("Filter = Point", said, StringComparison.Ordinal);
        Assert.Contains("MaxSize = 512", said, StringComparison.Ordinal);
        Assert.DoesNotContain("PixelSettings", said, StringComparison.Ordinal);
    }

    /// <summary>
    /// The settings that change an imported image's pixels, and the ones that only change how it is
    /// drawn: filter and aniso never, the wraps only while there are mipmaps, made wrapping at the
    /// edges, down only where it is not across's; what nothing said is equals the same said outright.
    /// </summary>
    [Fact]
    public void PixelsAreTheSettingsThatChangeAnImage()
    {
        ImportSettings plain = ImportSettings.NothingSaid;
        ImportSettings Said(ImportFilter filter = default, ImportWrap wrap = default, ImportMipmaps mipmaps = default, ImportMipFilter mipFilter = default, uint maxSize = 0, uint aniso = 0, ImportColor color = default) =>
            new(default, color, filter, wrap, mipmaps, mipFilter, maxSize, aniso);

        Assert.Equal(plain.PixelSettings(), Said(filter: ImportFilter.Point, aniso: 8).PixelSettings());
        Assert.Equal(plain.PixelSettings(), Said(ImportFilter.Trilinear, ImportWrap.Repeat, ImportMipmaps.On, ImportMipFilter.Box, 2048, 1, ImportColor.Srgb).PixelSettings());

        Assert.NotEqual(plain.PixelSettings(), Said(wrap: ImportWrap.Clamp).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), Said(wrap: ImportWrap.Mirror).PixelSettings());
        Assert.Equal(Said(mipmaps: ImportMipmaps.Off).PixelSettings(), Said(wrap: ImportWrap.Clamp, mipmaps: ImportMipmaps.Off).PixelSettings());

        ImportSettings clamped = Said(wrap: ImportWrap.Clamp);
        Assert.Equal(plain.PixelSettings(), (plain with { WrapV = ImportWrap.Repeat }).PixelSettings());
        Assert.Equal(clamped.PixelSettings(), (clamped with { WrapV = ImportWrap.Clamp }).PixelSettings());
        Assert.NotEqual(clamped.PixelSettings(), (clamped with { WrapV = ImportWrap.Repeat }).PixelSettings());
        Assert.NotEqual((clamped with { WrapV = ImportWrap.Repeat }).PixelSettings(), (plain with { WrapV = ImportWrap.Clamp }).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), (plain with { WrapV = ImportWrap.Mirror }).PixelSettings());
        Assert.Equal(Said(mipmaps: ImportMipmaps.Off).PixelSettings(), (Said(mipmaps: ImportMipmaps.Off) with { WrapV = ImportWrap.Clamp }).PixelSettings());

        Assert.NotEqual(plain.PixelSettings(), Said(mipmaps: ImportMipmaps.Off).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), Said(mipFilter: ImportMipFilter.Kaiser).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), Said(maxSize: 1024).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), Said(color: ImportColor.Linear).PixelSettings());

        // A sprite's pixels are a picture's; a single channel is a format of its own, and a normal
        // map is one once compressed - two channels - but numbers as any texture's are uncompressed.
        ImportSettings normal = plain with { TextureType = ImportTextureType.NormalMap };
        ImportSettings uncompressed = plain with { Compression = ImportCompression.Uncompressed };
        Assert.Equal(plain.PixelSettings(), (plain with { TextureType = ImportTextureType.Sprite }).PixelSettings());
        Assert.NotEqual(Said(color: ImportColor.Linear).PixelSettings(), normal.PixelSettings());
        Assert.Equal(
            (uncompressed with { Color = ImportColor.Linear }).PixelSettings(),
            (normal with { Compression = ImportCompression.Uncompressed }).PixelSettings());
        Assert.NotEqual(Said(color: ImportColor.Linear).PixelSettings(), (plain with { TextureType = ImportTextureType.SingleChannel }).PixelSettings());
        Assert.False(normal.Srgb);

        // Compression where it chooses another format: none, and high quality for color alone -
        // low quality is normal quality on a desktop GPU.
        Assert.NotEqual(plain.PixelSettings(), uncompressed.PixelSettings());
        Assert.Equal(plain.PixelSettings(), (plain with { Compression = ImportCompression.LowQuality }).PixelSettings());
        Assert.Equal(plain.PixelSettings(), (plain with { Compression = ImportCompression.NormalQuality }).PixelSettings());
        Assert.NotEqual(plain.PixelSettings(), (plain with { Compression = ImportCompression.HighQuality }).PixelSettings());
        Assert.Equal(normal.PixelSettings(), (normal with { Compression = ImportCompression.HighQuality }).PixelSettings());
    }

    /// <summary>
    /// A cubemap's pixels are its own, neither a picture's nor any other type's; its compression and
    /// its wrap change none of them, as it is always RGB9E5 and sampled across its faces' edges, and a
    /// phone's GPU is given the same; its size, mipmaps and sRGB do. Its sidecar names it in a word.
    /// </summary>
    [Fact]
    public void ACubemapsPixelsAreItsOwn()
    {
        ImportSettings cube = ImportSettings.NothingSaid with { TextureType = ImportTextureType.Cubemap };
        Assert.NotEqual(ImportSettings.NothingSaid.PixelSettings(), cube.PixelSettings());
        Assert.Equal(ImportTextureType.Cubemap, cube.PixelSettings().TextureType);

        Assert.Equal(cube.PixelSettings(), (cube with { Compression = ImportCompression.HighQuality }).PixelSettings());
        Assert.Equal(cube.PixelSettings(), (cube with { Compression = ImportCompression.Uncompressed }).PixelSettings());
        Assert.Equal(cube.PixelSettings(), (cube with { Wrap = ImportWrap.Mirror }).PixelSettings());
        Assert.Equal(cube.PixelSettings(), cube.PixelSettings(new ImportTarget(ImportGpu.Mobile, ImportFormat.Astc8x8)));

        Assert.NotEqual(cube.PixelSettings(), (cube with { MaxSize = 512 }).PixelSettings());
        Assert.NotEqual(cube.PixelSettings(), (cube with { Mipmaps = ImportMipmaps.Off }).PixelSettings());
        Assert.NotEqual(cube.PixelSettings(), (cube with { Color = ImportColor.Linear }).PixelSettings());
        Assert.True(cube.Srgb, "an 8-bit sky is color");

        Write("textures/sky.png");
        AssetDatabase.Open(_root).Set("textures/sky.png", cube);
        using JsonDocument read = JsonDocument.Parse(Sidecar("textures/sky.png"));
        Assert.Equal("cubemap", read.RootElement.GetProperty("import").GetProperty("type").GetString());
        Assert.Equal(cube, AssetDatabase.Open(_root).SettingsOf("textures/sky.png"));
    }

    /// <summary>
    /// A 3D texture's pixels are its grid, its type and its color alone: it is never scaled, compressed or given
    /// mipmaps, and a phone's GPU is given the same. Its sidecar names its shape in a word and its grid in numbers,
    /// and reads them back.
    /// </summary>
    [Fact]
    public void A3DTexturesPixelsAreItsGrid()
    {
        ImportSettings volume = ImportSettings.NothingSaid with { Shape = ImportShape.Volume, Columns = 16, Rows = 8 };
        Assert.True(volume.IsVolume);
        Assert.Equal((16u, 8u), (volume.SlicesAcross, volume.SliceRows));
        Assert.NotEqual(ImportSettings.NothingSaid.PixelSettings(), volume.PixelSettings());

        Assert.Equal(volume.PixelSettings(), (volume with { MaxSize = 256 }).PixelSettings());
        Assert.Equal(volume.PixelSettings(), (volume with { Compression = ImportCompression.HighQuality }).PixelSettings());
        Assert.Equal(volume.PixelSettings(), (volume with { Mipmaps = ImportMipmaps.Off, Wrap = ImportWrap.Clamp }).PixelSettings());
        Assert.Equal(volume.PixelSettings(), volume.PixelSettings(new ImportTarget(ImportGpu.Mobile, ImportFormat.Astc8x8)));

        Assert.NotEqual(volume.PixelSettings(), (volume with { Columns = 8 }).PixelSettings());
        Assert.NotEqual(volume.PixelSettings(), (volume with { Rows = 16 }).PixelSettings());
        Assert.NotEqual(volume.PixelSettings(), (volume with { TextureType = ImportTextureType.SingleChannel }).PixelSettings());
        Assert.NotEqual(volume.PixelSettings(), (volume with { Color = ImportColor.Linear }).PixelSettings());

        Write("textures/smoke.png");
        AssetDatabase.Open(_root).Set("textures/smoke.png", volume);
        using JsonDocument read = JsonDocument.Parse(Sidecar("textures/smoke.png"));
        JsonElement import = read.RootElement.GetProperty("import");
        Assert.Equal(("volume", 16, 8), (import.GetProperty("shape").GetString(), import.GetProperty("columns").GetInt32(), import.GetProperty("rows").GetInt32()));
        Assert.Equal(volume, AssetDatabase.Open(_root).SettingsOf("textures/smoke.png"));
    }

    /// <summary>
    /// A filter is read by its name, and one this build does not name - <c>linear</c> - is the default, and said; a
    /// size or a count out of its range is nothing said, and said in the notes.
    /// </summary>
    [Fact]
    public void ASidecarIsReadByWhatItsWordsMean()
    {
        Write("textures/a.png");
        Write("textures/a.png.abyss", """{ "version": 1, "guid": "0123456789abcdef0123456789abcdef", "import": { "filter": "point" } }""");
        Write("textures/b.png");
        Write("textures/b.png.abyss", """{ "version": 1, "guid": "1123456789abcdef0123456789abcdef", "import": { "filter": "linear", "maxSize": 1000, "aniso": 40 } }""");

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal(ImportFilter.Point, database.SettingsOf("textures/a.png").Filter);
        ImportSettings b = database.SettingsOf("textures/b.png");
        Assert.Equal(ImportFilter.Default, b.Filter);
        Assert.Contains(database.Notes, note => note.Contains("filter of 'linear'", StringComparison.Ordinal));
        Assert.Equal(0u, b.MaxSize);
        Assert.Equal(0u, b.Aniso);
        Assert.Contains(database.Notes, note => note.Contains("maxSize of 1000", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("aniso of 40", StringComparison.Ordinal));
    }
}
