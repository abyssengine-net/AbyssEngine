using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A clip's curves in its model's inspector: the fields a curve can write captured from the world;
/// one put on the picked clip, a key at its playhead, and picked; keys put where the curve already
/// is, moved and kept picked in the order of their times, and taken off, the last taking the curve;
/// made smooth; and applied into the model's sidecar.
/// </summary>
/// <remarks>The model is the sample's door.</remarks>
public sealed class ClipCurveEditingTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-clip-curves-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ClipCurveEditingTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Sample("door.gltf"), Path.Combine(Assets, "models", "door.gltf"));
    }

    private string Assets => Path.Combine(_game, "assets");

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

    /// <summary>A hinge, as a game declares one, its field table written out as the generator would measure it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Hinged
    {
        public float Open;
        public int Turns;
    }

    /// <summary>A latch, a component registered after the editor first heard of the game's.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Latch
    {
        public float Pull;
        public Vector3 Pins;
    }

    /// <summary>A creak, an animation event as a game declares one, whose fields no curve can write.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Creak
    {
        public float Loudness;
    }

    /// <summary>The door's inspector in an editor whose world knows a Hinged and a Creak, captured as the editor captures it.</summary>
    private (World World, EditorViewModel Editor, ImportViewModel Import) Door()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.RegisterComponent<Hinged>(
            [new ComponentFieldSpec("Open", 0, FieldKind.F32, 1), new ComponentFieldSpec("Turns", 4, FieldKind.I32, 1)],
            "Hinged");
        world.RegisterAnimationEvent<Creak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], [], "Creak");

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Models.Finish();
        editor.RequestCapture();
        editor.Show();

        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + DoorModel);
        ImportViewModel import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        return (world, editor, import);
    }

    /// <summary>
    /// Open picked and its playhead at a quarter second: Hinged.Open put on it, one key of nothing
    /// there, picked; put again, the same curve is picked rather than a second; a key at three
    /// quarters moved to 1, a key put at a half second where the line is — a half — and picked; the
    /// first moved past the last stays picked where it lands; made smooth; one key taken off picks
    /// none of its keys; applied, the sidecar keeps what is left, which the import gives its clip.
    /// </summary>
    [Fact]
    public void ACurveIsPutOnKeyedMovedMadeSmoothAndApplied()
    {
        (World world, EditorViewModel editor, ImportViewModel import) = Door();
        Assert.Equal(["Hinged.Open", "Hinged.Turns"], editor.Project.CurveFields);
        Assert.Equal(["Hinged.Open", "Hinged.Turns"], import.CurveFields());

        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        import.Timeline.Seek(0.25f);
        import.Lanes.AddCurve("Hinged.Open");
        Assert.Equal([new CurveKey(0.25f, 0f)], import.Lanes.CurvesOf("Open").Single().Keys);
        Assert.Equal((0, 0), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        Assert.True(import.Changed);
        import.Lanes.AddCurve("Hinged.Open");
        Assert.Single(import.Lanes.CurvesOf("Open"));

        import.Timeline.Seek(0.75f);
        import.Lanes.AddKey(0);
        Assert.Equal((0, 1), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        import.Lanes.MoveKey(0, 1, 0.75f, 1f);
        import.Timeline.Seek(0.5f);
        import.Lanes.AddKey(0);
        Assert.Equal([new CurveKey(0.25f, 0f), new CurveKey(0.5f, 0.5f), new CurveKey(0.75f, 1f)], import.Lanes.CurvesOf("Open")[0].Keys);
        Assert.Equal(1, import.Timeline.PickedKey);
        import.Lanes.AddKey(0);
        Assert.Equal(3, import.Lanes.CurvesOf("Open")[0].Keys.Count);

        import.Lanes.MoveKey(0, 0, 5f, 2f);
        Assert.Equal([new CurveKey(0.5f, 0.5f), new CurveKey(0.75f, 1f), new CurveKey(import.Timeline.Duration, 2f)], import.Lanes.CurvesOf("Open")[0].Keys);
        Assert.Equal(2, import.Timeline.PickedKey);
        import.Lanes.MoveKey(0, 2, float.NaN, 0f);
        Assert.Equal(2f, import.Lanes.CurvesOf("Open")[0].Keys[2].Value);

        import.Lanes.SetSmooth(0, true);
        Assert.True(import.Lanes.CurvesOf("Open")[0].Smooth);
        import.Lanes.RemoveKey(0, 2);
        Assert.Equal((0, (int?)null), (import.Timeline.PickedCurve, import.Timeline.PickedKey));

        Assert.True(import.Save());
        editor.Models.Finish();
        editor.Show();
        Assert.Equal(
            [new ClipCurve("Hinged.Open", true, [new CurveKey(0.5f, 0.5f), new CurveKey(0.75f, 1f)])],
            AssetDatabase.Open(Assets).ClipsOf(DoorModel).CurvesOf("Open"));
        Assert.Contains("\"curves\"", editor.Models.Imported(DoorModel)!.Clips, StringComparison.Ordinal);
        _ = world;
    }

    /// <summary>A key moved goes on and is sloped as it was: what a model's settings say of it kept.</summary>
    [Fact]
    public void AKeyMovedGoesOnAsItDid()
    {
        var database = AssetDatabase.Open(Assets);
        var shaped = new CurveKey(0.25f, 1f) { Ease = KeyEase.Constant, In = 0f, Out = 2f, Broken = true };
        Assert.True(database.Set(DoorModel, database.SettingsOf(DoorModel), database.ClipsOf(DoorModel).WithCurves("Open", [new ClipCurve("Hinged.Open", true, [shaped])])));
        (World _, EditorViewModel _, ImportViewModel import) = Door();
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        import.Lanes.MoveKey(0, 0, 0.5f, 3f);
        Assert.Equal([shaped with { Time = 0.5f, Value = 3f }], import.Lanes.CurvesOf("Open")[0].Keys);
    }

    /// <summary>
    /// A curve's last key taken off takes the curve, picking none; a curve taken off as a whole the
    /// same; and picking an event picks no curve, a curve no event, and another clip neither.
    /// </summary>
    [Fact]
    public void ACurvesLastKeyTakesItOff()
    {
        (World _, EditorViewModel _, ImportViewModel import) = Door();
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Close"));
        import.Lanes.AddCurve("Hinged.Open");
        import.Lanes.AddCurve("Hinged.Turns");
        Assert.Equal(["Hinged.Open", "Hinged.Turns"], import.Lanes.CurvesOf("Close").Select(curve => curve.Field));

        import.Lanes.RemoveKey(0, 0);
        Assert.Equal(["Hinged.Turns"], import.Lanes.CurvesOf("Close").Select(curve => curve.Field));
        Assert.Null(import.Timeline.PickedCurve);

        import.Timeline.PickCurve(0, 0);
        import.Timeline.PickEvent(0);
        Assert.Equal(((int?)null, (int?)null), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        import.Timeline.PickCurve(0, 0);
        Assert.Null(import.Timeline.PickedEvent);
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        Assert.Equal(((int?)null, (int?)null), (import.Timeline.PickedCurve, import.Timeline.PickedKey));

        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Close"));
        import.Timeline.PickCurve(0);
        import.Lanes.RemoveCurve(0);
        Assert.Empty(import.Lanes.CurvesOf("Close"));
        Assert.Null(import.Timeline.PickedCurve);
        Assert.False(import.Changed);
    }

    /// <summary>
    /// A component registered after the editor first heard of the game's — a script built again —
    /// has its fields offered at the next capture, all but a field of several values, which no
    /// curve's one number can write; and a capture with nothing new leaves the list as it was.
    /// </summary>
    [Fact]
    public void AComponentRegisteredLaterIsOfferedAtTheNextCapture()
    {
        (World world, EditorViewModel editor, ImportViewModel import) = Door();
        world.RegisterComponent<Latch>(
            [new ComponentFieldSpec("Pull", 0, FieldKind.F32, 1), new ComponentFieldSpec("Pins", 4, FieldKind.F32, 3)],
            "Latch");
        editor.RequestCapture();
        editor.Show();
        Assert.Equal(["Hinged.Open", "Hinged.Turns", "Latch.Pull"], editor.Project.CurveFields);
        Assert.Equal(["Hinged.Open", "Hinged.Turns", "Latch.Pull"], import.CurveFields());

        editor.RequestCapture();
        editor.Show();
        Assert.Equal(["Hinged.Open", "Hinged.Turns", "Latch.Pull"], editor.Project.CurveFields);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// A model's blend shapes are what + Curve offers a model's clips beside its components' fields:
    /// each by the path down to the node drawing it, as the model's clips name its nodes, and its
    /// name; a curve put on one sets it there, and put again picks the one already there.
    /// </summary>
    [Fact]
    public void AModelsBlendShapesAreOfferedToItsClipsCurves()
    {
        var face = new Abyss.Core.Scenes.ModelMesh("Face", []) { Shapes = [new("Smile", 0f), new("Blink", 0f)] };
        var described = new Abyss.Core.Scenes.ModelDescription(
            null,
            [0],
            [new("Body", Vector3.Zero, Quaternion.Identity, Vector3.One, null, [1]), new("Head", Vector3.Zero, Quaternion.Identity, Vector3.One, 0, [])],
            [face],
            [],
            [])
        {
            Paths = [[], ["Head"]],
        };
        Assert.Equal([new CurveShape("Head", "Smile"), new CurveShape("Head", "Blink")], ImportViewModel.ShapesOf(described));
        Assert.Equal(("BlendShapes.Smile", "Head · Smile"), (new CurveShape("Head", "Smile").Field, new CurveShape("Head", "Smile").Label));
        Assert.Empty(ImportViewModel.ShapesOf(null));

        (World _, EditorViewModel _, ImportViewModel import) = Door();
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        import.Lanes.AddShapeCurve(new CurveShape("Head", "Smile"));
        ClipCurve curve = Assert.Single(import.Lanes.CurvesOf("Open"));
        Assert.Equal(("BlendShapes.Smile", "Head"), (curve.Field, curve.Path));
        import.Lanes.AddShapeCurve(new CurveShape("Head", "Smile"));
        Assert.Single(import.Lanes.CurvesOf("Open"));
    }
}
