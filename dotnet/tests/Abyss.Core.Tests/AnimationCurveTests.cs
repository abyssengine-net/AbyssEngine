using System.Runtime.InteropServices;
using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A hinge's state, as a game's component: how far open, and how many turns.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Hinged
{
    /// <summary>How far open: 0 shut, 1 open.</summary>
    public float Open;

    /// <summary>How many turns.</summary>
    public int Turns;
}

/// <summary>Hinged as a game's scripts built again declare it: a field renamed.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Rebuilt
{
    /// <summary>How far it has swung.</summary>
    public float Swing;
}

/// <summary>
/// A clip's curves from C#: a field named as <c>Component.Field</c> written on its animator as the
/// clip plays; a curve's value between its keys, straight and smooth; kept in its settings and
/// written as the importer reads them; and the fields a curve can name, a game's components' and
/// not its events'.
/// </summary>
/// <remarks>The model is the sample's door. Bevy's clock moves as the real one does here.</remarks>
public sealed class AnimationCurveTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-animation-curves-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AnimationCurveTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        File.Copy(Sample("door.gltf"), Path.Combine(_root, "assets", "models", "door.gltf"));
    }

    private string Artifact => Path.Combine(_root, "cache", "door" + ModelImporter.Extension);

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

    private static string Sample(string model)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", model);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    /// <summary>
    /// Open given curves for Hinged's Open, 0 to 1, and its Turns, 0 to 4: played to its end on an
    /// instance whose root carries a Hinged, both written — the whole number as one — and an
    /// instance without one left as it is.
    /// </summary>
    [Fact]
    public void AClipsCurvesWriteTheFieldsTheyNameOnItsAnimator()
    {
        ClipSettings clips = ClipSettings.Default.WithCurves(
            "Open",
            [
                new ClipCurve("Hinged.Open", false, [new CurveKey(0f, 0f), new CurveKey(0.8f, 1f)]),
                new ClipCurve("Hinged.Turns", false, [new CurveKey(0f, 0f), new CurveKey(0.8f, 4f)]),
            ]);
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "door.gltf"), ImportSettings.NothingSaid, Artifact, clips);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", Artifact);
        ComponentType<Hinged> hinged = Hinged.Register(world);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/door.gltf", new AssetGuid(Guid.NewGuid()), keepHierarchy: false, _ => AssetGuid.None, []);
        ulong door = SceneFile.Apply(world, prefab).Entities[0];
        ulong other = SceneFile.Apply(world, prefab).Entities[0];
        Assert.True(world.AddComponent(door, hinged.Id));

        ClipId open = world.LoadClip("models/door.gltf#Open");
        for (int frame = 0; frame < 500 && world.StateOf(open) != AssetState.Loaded; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        world.Play(door, open, loop: false);
        world.Play(other, open, loop: false);
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !(world.AnimatorOf(door).Finished && world.AnimatorOf(other).Finished))
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        world.RunBevyFrame();
        Span<byte> bytes = stackalloc byte[8];
        world.ReadComponent(door, hinged.Id, bytes);
        Hinged read = MemoryMarshal.Read<Hinged>(bytes);
        Assert.Equal((1f, 4), (read.Open, read.Turns));
        Assert.Throws<AbyssException>(() => world.ReadComponent(other, hinged.Id, new byte[8]));
    }

    /// <summary>
    /// A curve's value: its first key's before it and its last's after it, a straight line between
    /// keys, and, smooth, a cubic through them as the engine draws it — the same numbers the engine's
    /// own tests give.
    /// </summary>
    [Fact]
    public void ACurveIsSampledBetweenItsKeysAsTheEngineSamplesIt()
    {
        var curve = new ClipCurve("Footing.Plant", false, [new CurveKey(0f, 0f), new CurveKey(1f, 1f), new CurveKey(2f, 0f)]);
        Assert.Equal([0f, 0f, 0.5f, 1f, 0.75f, 0f], new[] { -1f, 0f, 0.5f, 1f, 1.25f, 3f }.Select(curve.Sample));

        ClipCurve smooth = curve with { Smooth = true };
        Assert.Equal(0.625f, smooth.Sample(0.5f), 1e-5f);
        Assert.Equal(0.625f, smooth.Sample(1.5f), 1e-5f);
        Assert.Equal(1f, smooth.Sample(1f), 1e-6f);
        Assert.Equal(4f, new ClipCurve("A.B", false, [new CurveKey(0.3f, 4f)]).Sample(9f));
    }

    /// <summary>
    /// Between two keys a curve goes on as the first says — its value held, a straight line, or a
    /// cubic in a curve straight elsewhere — and a key saying nothing as its curve does: the numbers
    /// the engine's own test gives. Written after a key's time and value where it says one, read back,
    /// and a key naming anything else not a curve.
    /// </summary>
    [Fact]
    public void ACurveGoesOnFromEachKeyAsTheKeySaysAsTheEngineHasIt()
    {
        var curve = new ClipCurve("Footing.Plant", false,
        [
            new CurveKey(0f, 0f) { Ease = KeyEase.Constant },
            new CurveKey(1f, 1f) { Ease = KeyEase.Smooth },
            new CurveKey(2f, 0f),
            new CurveKey(3f, 0f) { Ease = KeyEase.Linear },
            new CurveKey(4f, 2f),
        ]);
        float[] times = [0f, 0.99f, 1f, 1.5f, 2.5f, 3.5f, 4f];
        float[] values = [0f, 0f, 1f, 0.5625f, 0f, 1f, 2f];
        for (int at = 0; at < times.Length; at++)
        {
            Assert.Equal(values[at], curve.Sample(times[at]), 1e-5f);
        }

        Assert.Equal(KeyEase.Linear, curve.EaseOf(curve.Keys[2]));
        ClipCurve smooth = curve with { Smooth = true };
        Assert.Equal(KeyEase.Smooth, smooth.EaseOf(smooth.Keys[2]));
        Assert.Equal(-0.1875f, smooth.Sample(2.5f), 1e-5f);
        Assert.Equal(KeyEase.Constant, smooth.EaseOf(smooth.Keys[0]));
        Assert.NotEqual(curve.Keys[1], curve.Keys[1] with { Ease = KeyEase.Linear });

        ClipSettings eased = ClipSettings.Default.WithCurves("Walk", [curve]);
        Assert.Equal(
            """{"curves":{"Walk":[{"field":"Footing.Plant","keys":[{"time":0,"value":0,"ease":"constant"},{"time":1,"value":1,"ease":"smooth"},{"time":2,"value":0},{"time":3,"value":0,"ease":"linear"},{"time":4,"value":2}]}]}}""",
            eased.ToJson());
        Assert.Equal([null, "smooth", "linear", "constant"], Enum.GetValues<KeyEase>().Select(KeyEases.NameOf));
        Assert.Null(KeyEases.Named("curve"));
        Assert.Null(KeyEases.Named("bouncy"));

        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "Walk": [
                {"field": "Footing.Plant", "keys": [{ "time": 0, "value": 0, "ease": "constant" }, { "time": 1, "value": 1, "ease": "smooth" }, { "time": 2, "value": 0 }, { "time": 3, "value": 0, "ease": "linear" }, { "time": 4, "value": 2 }]},
                {"field": "Footing.Plant", "keys": [{ "time": 0, "value": 0, "ease": "bouncy" }]},
                {"field": "Footing.Plant", "keys": [{ "time": 0, "value": 0, "ease": 1 }]},
                {"field": "Footing.Plant", "keys": [{ "time": 0, "value": 0, "ease": "linear", "spin": 1 }]}
              ]
            }
            """);
        var notes = new List<string>();
        Dictionary<string, IReadOnlyList<ClipCurve>> read = ClipSettings.ReadCurves(written.RootElement, "models/walk.glb", notes);
        Assert.Equal([curve], read["Walk"]);
        Assert.Equal(3, notes.Count);
    }

    /// <summary>
    /// A model's clip's curves are kept as a clip file keeps its own, whatever order they are given or
    /// read in: the Animator's before an object's under it, a game's fields before blend shapes'
    /// weights, then by name.
    /// </summary>
    [Fact]
    public void AModelsClipCurvesAreKeptInTheOrderTheyAreListed()
    {
        CurveKey[] keys = [new CurveKey(0f, 0f), new CurveKey(1f, 1f)];
        ClipSettings clips = ClipSettings.Default.WithCurves(
            "Wave",
            [
                new ClipCurve("Hinged.Open", false, keys) { Path = "Arm" },
                new ClipCurve(BlendShapes.FieldOf("Smile"), false, keys),
                new ClipCurve("Hinged.Turns", false, keys),
                new ClipCurve("Hinged.Open", false, keys),
            ]);
        (string, string)[] listed = [("", "Hinged.Open"), ("", "Hinged.Turns"), ("", "BlendShapes.Smile"), ("Arm", "Hinged.Open")];
        Assert.Equal(listed, clips.CurvesOf("Wave").Select(curve => (curve.Path, curve.Field)));

        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "Wave": [
                {"path": "Arm", "field": "Hinged.Open", "keys": [{ "time": 0, "value": 0 }]},
                {"field": "BlendShapes.Smile", "keys": [{ "time": 0, "value": 0 }]},
                {"field": "Hinged.Turns", "keys": [{ "time": 0, "value": 0 }]},
                {"field": "Hinged.Open", "keys": [{ "time": 0, "value": 0 }]}
              ]
            }
            """);
        Dictionary<string, IReadOnlyList<ClipCurve>> read = ClipSettings.ReadCurves(written.RootElement, "models/wave.glb", []);
        Assert.Equal(listed, read["Wave"].Select(curve => (curve.Path, curve.Field)));
    }

    /// <summary>
    /// A key's slopes shape a smooth curve as the engine's own test has it: flat at both ends it eases
    /// in and out, slower than a straight line at a quarter of the way and as fast at the half; one
    /// steeper leaving the first key overshoots; a slope set at one end leaves the other the curve's
    /// own, the slope between its neighbors. Written only where set, slopes and broken read back as
    /// they were, each key on a line of its own in a clip file.
    /// </summary>
    [Fact]
    public void AKeysSlopesShapeTheCurveBetweenKeysAsTheEngineHasIt()
    {
        static ClipCurve Curve(params CurveKey[] keys) => new("Footing.Plant", true, keys);
        static CurveKey Flat(float time, float value) => new(time, value) { In = 0f, Out = 0f };

        ClipCurve eased = Curve(Flat(0f, 0f), Flat(1f, 1f));
        Assert.Equal(0.15625f, eased.Sample(0.25f), 1e-5f);
        Assert.Equal(0.5f, eased.Sample(0.5f), 1e-5f);
        Assert.Equal(0.25f, Curve(new CurveKey(0f, 0f), new CurveKey(1f, 1f)).Sample(0.25f), 1e-5f);

        ClipCurve thrown = Curve(new CurveKey(0f, 0f) { Out = 6f }, new CurveKey(1f, 1f) { In = 0f });
        Assert.Contains(Enumerable.Range(0, 100), at => thrown.Sample(at / 100f) > 1f);

        ClipCurve half = Curve(new CurveKey(0f, 0f), new CurveKey(1f, 1f) { In = 0f });
        Assert.Equal(1f, half.AutoSlope(0));
        Assert.Equal((1f, 1f), half.SlopesOf(0));
        Assert.Equal((-2f * 0.125f) + (3f * 0.25f) + (0.125f - 0.5f + 0.5f), half.Sample(0.5f), 1e-5f);
        Assert.Equal(0f, Curve(new CurveKey(0f, 0f), new CurveKey(1f, 1f), new CurveKey(2f, 0f)).AutoSlope(1));

        var document = new AnimationClipDocument();
        document.Curves.Add(Curve(new CurveKey(0f, 0f) { Out = 6f, Broken = true }, new CurveKey(1f, 1f) { In = -0.5f, Ease = KeyEase.Linear }));
        string text = document.Text();
        string[] lines = text.Split('\n');
        Assert.Contains("""        { "time": 0, "value": 0, "out": 6, "broken": true },""", lines);
        Assert.Contains("""        { "time": 1, "value": 1, "ease": "linear", "in": -0.5 }""", lines);
        Assert.Equal(document.Curves, AnimationClipDocument.Parse(text).Curves);
        Assert.Equal(
            """{"curves":{"Walk":[{"field":"Footing.Plant","smooth":true,"keys":[{"time":0,"value":0,"out":6,"broken":true},{"time":1,"value":1,"ease":"linear","in":-0.5}]}]}}""",
            ClipSettings.Default.WithCurves("Walk", document.Curves).ToJson());
    }

    /// <summary>
    /// A clip's curves in its settings: written as the importer reads them, smooth only when it is,
    /// their keys in the order of their times; none says nothing; and two alike, curves and all.
    /// </summary>
    [Fact]
    public void AClipsCurvesAreKeptInItsSettings()
    {
        ClipSettings curved = ClipSettings.Default.WithCurves("Walk", [new ClipCurve("Footing.Plant", true, [new CurveKey(0.5f, 0f), new CurveKey(0f, 1f)])]);
        Assert.False(curved.SaysNothing);
        Assert.Equal([new CurveKey(0f, 1f), new CurveKey(0.5f, 0f)], curved.CurvesOf("Walk")[0].Keys);
        Assert.Equal(
            """{"curves":{"Walk":[{"field":"Footing.Plant","smooth":true,"keys":[{"time":0,"value":1},{"time":0.5,"value":0}]}]}}""",
            curved.ToJson());
        Assert.Equal(curved, ClipSettings.Default.WithCurves("Walk", [.. curved.CurvesOf("Walk")]));
        Assert.NotEqual(curved, curved.WithCurves("Walk", [curved.CurvesOf("Walk")[0] with { Smooth = false }]));
        Assert.True(curved.WithCurves("Walk", []).SaysNothing);
    }

    /// <summary>
    /// A curve says what under its animator it writes on and the unit of a length, written only where
    /// they say something and read back as they were; a path with a name missing, or a unit CSS has
    /// no name for, is not a curve. Two curves alike but for either are not alike.
    /// </summary>
    [Fact]
    public void ACurveSaysWhatItWritesOnAndTheUnitOfALength()
    {
        var keys = new[] { new CurveKey(0f, -20f), new CurveKey(0.25f, 0f) };
        var left = new ClipCurve("Node.left", false, keys) { Path = "Panel/Title", Unit = LengthUnit.Percent };
        var own = new ClipCurve("BackgroundColor.a", false, keys);
        ClipSettings curved = ClipSettings.Default.WithCurves("Show", [left, own]);
        Assert.Equal(
            """{"curves":{"Show":[{"field":"BackgroundColor.a","keys":[{"time":0,"value":-20},{"time":0.25,"value":0}]},{"path":"Panel/Title","field":"Node.left","unit":"%","keys":[{"time":0,"value":-20},{"time":0.25,"value":0}]}]}}""",
            curved.ToJson());
        Assert.NotEqual(left, left with { Path = "Panel" });
        Assert.NotEqual(left, left with { Unit = LengthUnit.Vw });
        Assert.Equal(["px", "%", "vw", "vh", "vmin", "vmax", "em", "rem"], Enum.GetValues<LengthUnit>().Select(LengthUnits.NameOf));
        Assert.All(Enum.GetValues<LengthUnit>(), unit => Assert.Equal(unit, LengthUnits.Named(LengthUnits.NameOf(unit))));
        Assert.Null(LengthUnits.Named("pt"));

        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "Show": [
                {"path": "Panel/Title", "field": "Node.left", "unit": "%", "keys": [{ "time": 0, "value": -20 }, { "time": 0.25, "value": 0 }]},
                {"path": "", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": -20 }, { "time": 0.25, "value": 0 }]},
                {"path": "Panel//Title", "field": "Node.left", "keys": [{ "time": 0, "value": 1 }]},
                {"path": 3, "field": "Node.left", "keys": [{ "time": 0, "value": 1 }]},
                {"field": "Node.left", "unit": "pt", "keys": [{ "time": 0, "value": 1 }]},
                {"field": "Node.left", "unit": 1, "keys": [{ "time": 0, "value": 1 }]}
              ]
            }
            """);
        var notes = new List<string>();
        Dictionary<string, IReadOnlyList<ClipCurve>> read = ClipSettings.ReadCurves(written.RootElement, "models/menu.glb", notes);
        Assert.Equal([own, left], read["Show"]);
        Assert.Equal(4, notes.Count);
    }

    /// <summary>
    /// The fields a curve can name: each number of a component declared from C#, and nothing of an
    /// animation event's; a name registered again — a game's scripts built again — names the newest
    /// registration's fields.
    /// </summary>
    [Fact]
    public void TheFieldsACurveCanNameAreAGamesComponents()
    {
        using World world = World.Create();
        int before = world.ComponentsVersion;
        Hinged.Register(world);
        Creak.Register(world);
        Assert.NotEqual(before, world.ComponentsVersion);
        Assert.Contains("Hinged.Open", world.CurveFields());
        Assert.Contains("Hinged.Turns", world.CurveFields());
        Assert.DoesNotContain(world.CurveFields(), field => field.StartsWith("Creak.", StringComparison.Ordinal));

        world.RegisterComponent<Rebuilt>([new ComponentFieldSpec("Swing", 0, FieldKind.F32, 1)], "Hinged");
        Assert.Equal(["Hinged.Swing"], world.CurveFields().Where(field => field.StartsWith("Hinged.", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A clip's curves read back from what was written, and what is not a curve — a field with no
    /// dot or nothing either side of it, no keys, a key before the clip, a key of one number, a time
    /// that is not a number, smooth that is not a flag, no keys at all — left out and said; and
    /// curves not kept by clip said.
    /// </summary>
    [Fact]
    public void AClipsCurvesAreReadBackAndWhatIsNotOneIsSaid()
    {
        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "Walk": [
                {"field": "Footing.Plant", "smooth": true, "keys": [{ "time": 0.5, "value": 0 }, { "time": 0, "value": 1 }]},
                {"field": "Plant", "keys": [{ "time": 0, "value": 1 }]},
                {"field": ".Plant", "keys": [{ "time": 0, "value": 1 }]},
                {"field": "Footing.Plant", "keys": []},
                {"field": "Footing.Plant", "keys": [{ "time": -1, "value": 1 }]},
                {"field": "Footing.Plant", "keys": [{ "time": 1 }]},
                {"field": "Footing.Plant", "keys": [{ "time": "a", "value": 1 }]},
                {"field": "Footing.Plant", "smooth": "yes", "keys": [{ "time": 0, "value": 1 }]},
                {"field": "Footing.Plant"}
              ],
              "Run": 3
            }
            """);
        var notes = new List<string>();
        Dictionary<string, IReadOnlyList<ClipCurve>> read = ClipSettings.ReadCurves(written.RootElement, "models/fox.glb", notes);
        Assert.Equal(["Walk"], read.Keys);
        Assert.Equal([new ClipCurve("Footing.Plant", true, [new CurveKey(0f, 1f), new CurveKey(0.5f, 0f)])], read["Walk"]);
        Assert.Equal(9, notes.Count);

        notes.Clear();
        using JsonDocument listed = JsonDocument.Parse("[]");
        Assert.Empty(ClipSettings.ReadCurves(listed.RootElement, "models/fox.glb", notes));
        Assert.Single(notes);
    }
}
