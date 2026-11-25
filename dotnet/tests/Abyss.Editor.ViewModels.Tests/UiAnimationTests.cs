using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A UI element animated in the Animation window: the values of it a clip animates, listed by what it
/// carries; an edit recorded as the keys of what it changed; an Animator made for a document's
/// element playing on real time; a property added keyed from what is shown; and Record keying what an
/// edit changes in place of the document, at a playhead past the clip's end.
/// </summary>
public sealed class UiAnimationTests : IDisposable
{
    private const string Menu =
        """
        {
          "abyssScene": 1,
          "assets": [],
          "entities": [
            { "name": "Menu", "components": { "Node": {} } },
            { "name": "Panel", "parent": 0, "components": {
              "Node": { "width": { "Px": 100.0 } },
              "UiOpacity": { "opacity": 1.0 },
              "BackgroundColor": { "0": { "Srgba": { "red": 1.0, "green": 0.0, "blue": 0.0, "alpha": 1.0 } } } } }
          ]
        }
        """;

    private const string Red = """{"Srgba":{"red":1.0,"green":0.0,"blue":0.0,"alpha":1.0}}""";
    private const string Blue = """{"Srgba":{"red":0.0,"green":0.0,"blue":1.0,"alpha":0.5}}""";
    private const string Green = """{"Srgba":{"red":0.0,"green":1.0,"blue":0.0,"alpha":1.0}}""";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-ui-animation-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiAnimationTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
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

    /// <summary>The values an element offers to animate are those whose component it carries, in the order the list has them.</summary>
    [Fact]
    public void AnElementsValuesAClipAnimatesAreListedByWhatItCarries()
    {
        Assert.Equal(
            ["Position", "Scale", "Rotation", "Background Color", "Border Color", "Left", "Top", "Width", "Height"],
            UiAnimation.Of(["Node", "UiTransform", "BackgroundColor", "BorderColor"]).Select(property => property.Name));
        Assert.Equal(["TextColor.r", "TextColor.g", "TextColor.b", "TextColor.a"], Assert.Single(UiAnimation.Of(["TextColor"])).Fields);
        Assert.Equal(["ImageNode.color.r", "ImageNode.color.g", "ImageNode.color.b", "ImageNode.color.a"], Assert.Single(UiAnimation.Of(["ImageNode"])).Fields);
        Assert.Equal(["UiTransform.translation.x", "UiTransform.translation.y"], UiAnimation.All[0].Fields);
        Assert.Equal(["UiOpacity.opacity"], Assert.Single(UiAnimation.Of(["UiOpacity"])).Fields);
        Assert.Equal(["Rotation", "Opacity", "Left"], UiAnimation.Of(["UiOpacity", "UiTransform", "Node"]).Select(property => property.Name).Skip(2).Take(3));
        Assert.Empty(UiAnimation.Of(["Transform"]));
    }

    /// <summary>
    /// An element's opacity, a number, is keyed as it is edited with Record on, and while the canvas
    /// holds the clip the Inspector shows the clip's at the playhead, marked.
    /// </summary>
    [Fact]
    public void AnElementsOpacityIsRecordedAndShown()
    {
        (EditorViewModel editor, World _, ulong menu, ulong panel) = Opened();
        AnimationWindowViewModel window = editor.AnimationWindow;
        editor.Select(menu);
        Show(editor);
        Assert.True(window.Create());
        Show(editor);
        Show(editor);
        Show(editor);
        editor.Select(panel);
        Show(editor);
        Assert.True(window.SetRecording(true));

        ComponentViewModel Faded() => Assert.Single(editor.Inspector.Components, component => component.Name == "UiOpacity");
        FieldValueViewModel Opacity() => Assert.Single(Assert.Single(Faded().Fields, field => field.Name == "opacity").Values);
        FieldValueViewModel was = Opacity();
        FieldEdit Edit(double to) => new(panel, Faded().Id, was.Offset, was.Kind, to);
        editor.Do(new FieldChange(Edit(1.0), Edit(0.25), "opacity"));
        ClipCurve curve = window.Document!.Curves.Single(curve => curve.Field == "UiOpacity.opacity");
        Assert.Equal(0.25f, curve.Keys.Single().Value, 3);

        int index = window.Document!.Curves.FindIndex(each => each.Field == "UiOpacity.opacity");
        Assert.True(window.SetValues([(index, 0.5f)]));
        window.Tick(0f, shown: true);
        Show(editor);
        FieldViewModel shown = Assert.Single(Faded().Fields, field => field.Name == "opacity");
        Assert.True(shown.Animated);
        Assert.Equal(0.5, Assert.Single(shown.Values).Value, 3);
    }

    /// <summary>
    /// An edit with Record on keys what it changed: a length in its new unit, from nothing where the
    /// unit changed; a color as its four parts in sRGB, a linear one turned to sRGB, a border's side
    /// its own; and none for a length the layout works out, a color space it does not read, or what
    /// a clip does not animate.
    /// </summary>
    [Fact]
    public void AnEditRecordedIsTheKeysOfWhatItChanged()
    {
        Assert.Equal([new RecordedKey("Node.width", LengthUnit.Px, 10f, 20f)], UiAnimation.KeysOf("Node", "width", """{"Px":10}""", """{"Px":20}"""));
        Assert.Equal([new RecordedKey("Node.left", LengthUnit.Percent, 0f, 50f)], UiAnimation.KeysOf("Node", "left", """{"Px":10}""", """{"Percent":50}"""));
        Assert.Equal(
            [new RecordedKey("UiTransform.translation.x", LengthUnit.Vw, 1f, 2f)],
            UiAnimation.KeysOf("UiTransform", "translation.x", """{"Vw":1}""", """{"Vw":2}"""));
        Assert.Empty(UiAnimation.KeysOf("Node", "width", """{"Px":10}""", "\"Auto\""));
        Assert.Empty(UiAnimation.KeysOf("Outline", "width", """{"Px":10}""", """{"Px":20}"""));

        Assert.Equal(
            [
                new RecordedKey("BackgroundColor.r", LengthUnit.Px, 1f, 0f),
                new RecordedKey("BackgroundColor.g", LengthUnit.Px, 0f, 0f),
                new RecordedKey("BackgroundColor.b", LengthUnit.Px, 0f, 1f),
                new RecordedKey("BackgroundColor.a", LengthUnit.Px, 1f, 0.5f),
            ],
            UiAnimation.KeysOf("BackgroundColor", "0", Red, Blue));
        Assert.Equal("BorderColor.left.a", UiAnimation.KeysOf("BorderColor", "left", Red, Blue)[3].Field);
        Assert.Equal("TextColor.g", UiAnimation.KeysOf("TextColor", "0", Red, Blue)[1].Field);
        Assert.Equal("ImageNode.color.b", UiAnimation.KeysOf("ImageNode", "color", Red, Blue)[2].Field);

        IReadOnlyList<RecordedKey> linear = UiAnimation.KeysOf(
            "BackgroundColor", "0", Red, """{"LinearRgba":{"red":0.21404114,"green":0.0,"blue":0.0,"alpha":1.0}}""");
        Assert.Equal(0.5f, linear[0].After, 3);
        Assert.Empty(UiAnimation.KeysOf("BackgroundColor", "0", Red, """{"Hsla":{"hue":0.0,"saturation":1.0,"lightness":0.5,"alpha":1.0}}"""));
        Assert.Empty(UiAnimation.KeysOf("Visibility", "", "\"Hidden\"", "\"Visible\""));
    }

    /// <summary>
    /// A document's element given a clip by Create plays on real time, its Animator ticked so; what
    /// it moves is listed, itself first; a property added is keyed from what is shown. With Record on,
    /// what an edit changes of what it moves is keyed at the playhead — past the clip's end, which it
    /// makes longer — the document left as it was and the clip written as one step each; a curve
    /// made for a value starts from what it was. Record off, the edit is the document's.
    /// </summary>
    [Fact]
    public void ADocumentsElementIsAnimatedOnRealTimeItsValuesAddedAndRecorded()
    {
        (EditorViewModel editor, World world, ulong menu, ulong panel) = Opened();
        AnimationWindowViewModel window = editor.AnimationWindow;
        editor.Select(menu);
        Show(editor);
        Assert.True(window.IsElement);
        Assert.False(window.HasAnimator);
        Assert.False(window.SetRecording(true), "nothing to key yet");

        // Made in the folder the Project panel has open: the document's, which it was opened from.
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/ui")!);
        Assert.True(window.Create());
        Show(editor);
        Show(editor);
        Show(editor);
        ComponentId animator = world.ComponentByName("Animator")!.Value;
        Assert.Contains(animator, world.ComponentsOf(menu));
        ComponentField unscaled = world.LayoutOf(animator)!["unscaled_time"];
        Span<byte> held = stackalloc byte[world.LayoutOf(animator)!.Size];
        world.ReadComponent(menu, animator, held);
        Assert.Equal(1, held[unscaled.Offset]);
        Assert.Equal("ui/Menu.anim", window.Clip?.Path);
        Assert.Equal([(menu, ""), (panel, "Panel")], window.Animated.Select(each => (each.Entity, each.Path)));

        // The panel's background, keyed from what is shown.
        window.AddProperty(window.Animated[1], UiAnimation.All.Single(property => property.Name == "Background Color"));
        ClipCurve[] curves = [.. window.Document!.Curves];
        Assert.Equal(["BackgroundColor.r", "BackgroundColor.g", "BackgroundColor.b", "BackgroundColor.a"], curves.Select(curve => curve.Field));
        Assert.All(curves, curve => Assert.Equal("Panel", curve.Path));
        Assert.Equal([1f, 0f, 0f, 1f], curves.Select(curve => curve.Keys.Single().Value));
        window.AddProperty(window.Animated[1], UiAnimation.All.Single(property => property.Name == "Background Color"));
        Assert.Equal(curves, window.Document!.Curves);

        // The panel picked, its Animator's clip still shown; Record keys its edits half a second in.
        editor.Select(panel);
        Show(editor);
        Assert.Equal(menu, window.Entity);
        Assert.True(window.SetRecording(true));
        window.SeekFrame(0.5f);
        Assert.Equal(0.5f, window.Timeline.Time, 3);
        ComponentId background = world.ComponentByName("BackgroundColor")!.Value;
        ComponentId node = world.ComponentByName("Node")!.Value;
        int steps = editor.History.Count;
        editor.Do(new ChoiceChange(panel, background, "0", Red, Blue, "background"));
        editor.Do(new ChoiceChange(panel, node, "width", """{"Px":100.0}""", """{"Px":150.0}""", "width"));
        Assert.Contains("\"red\":1", world.ChoicesIn(panel, background)["0"].Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(steps + 2, editor.History.Count);

        curves = [.. window.Document!.Curves];
        Assert.Equal([new CurveKey(0f, 0f), new CurveKey(0.5f, 1f)], curves.Single(curve => curve.Field == "BackgroundColor.b").Keys);
        ClipCurve width = curves.Single(curve => curve.Field == "Node.width");
        Assert.Equal(("Panel", LengthUnit.Px), (width.Path, width.Unit));
        Assert.Equal([new CurveKey(0f, 100f), new CurveKey(0.5f, 150f)], width.Keys);
        Assert.Equal(0.5f, window.Timeline.Duration, 3);

        // Again at the same time: the key there given the new value, going on and sloped as it was.
        window.PickMarks([new SheetMark(MarkKind.Key, window.Document!.Curves.FindIndex(curve => curve.Field == "Node.width"), 0.5f)]);
        Assert.True(window.SetEase(KeyEase.Constant));
        Assert.True(window.SetTangent(KeyTangent.Flat));
        editor.Do(new ChoiceChange(panel, node, "width", """{"Px":150.0}""", """{"Px":180.0}""", "width"));
        Assert.Equal(
            [new CurveKey(0f, 100f), new CurveKey(0.5f, 180f) { Ease = KeyEase.Constant, In = 0f, Out = 0f }],
            window.Document!.Curves.Single(curve => curve.Field == "Node.width").Keys);

        // Off: the edit is the document's.
        window.SetRecording(false);
        editor.Do(new ChoiceChange(panel, background, "0", Red, Blue, "background"));
        Assert.Contains("\"blue\":1", world.ChoicesIn(panel, background)["0"].Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    /// <summary>
    /// With Record on, the numbers of an element's transform the Inspector changes are keyed: a
    /// scale's each, and a turn from its two numbers changed together, in degrees; one of them alone
    /// keys nothing, and is the document's.
    /// </summary>
    [Fact]
    public void AnElementsScaleAndTurnAreRecorded()
    {
        (EditorViewModel editor, World world, ulong menu, ulong panel) = Opened();
        AnimationWindowViewModel window = editor.AnimationWindow;
        editor.Select(menu);
        Show(editor);
        Assert.True(window.Create());
        Show(editor);
        Show(editor);
        Show(editor);
        editor.Select(panel);
        Show(editor);
        Assert.True(window.SetRecording(true));

        ComponentViewModel moved = Assert.Single(editor.Inspector.Components, component => component.Name == "UiTransform");
        FieldValueViewModel Value(string row, string label) =>
            Assert.Single(Assert.Single(moved.Fields, field => field.Name == row).Values, value => value.Label == label);
        FieldEdit Edit(FieldValueViewModel value, double to) => new(panel, moved.Id, value.Offset, value.Kind, to);

        FieldValueViewModel x = Value("scale", "x");
        editor.Do(new FieldChange(Edit(x, 1.0), Edit(x, 2.0), "scale"));
        (FieldValueViewModel cos, FieldValueViewModel sin) = (Value("rotation", "cos"), Value("rotation", "sin"));
        editor.Do(new FieldsChange([Edit(cos, 1.0), Edit(sin, 0.0)], [Edit(cos, 0.0), Edit(sin, 1.0)], "rotation"));
        IReadOnlyList<ClipCurve> curves = window.Document!.Curves;
        Assert.Equal([new CurveKey(0f, 2f)], curves.Single(curve => curve.Field == "UiTransform.scale.x").Keys);
        Assert.Equal(90f, curves.Single(curve => curve.Field == "UiTransform.rotation").Keys.Single().Value, 3);

        int steps = editor.History.Count;
        editor.Do(new FieldChange(Edit(cos, 1.0), Edit(cos, 0.5), "rotation"));
        Assert.Equal(steps + 1, editor.History.Count);
        Assert.Equal(90f, window.Document!.Curves.Single(curve => curve.Field == "UiTransform.rotation").Keys.Single().Value, 3);
    }

    /// <summary>
    /// While the Animation window holds its clip on the canvas, the Inspector shows what the clip
    /// writes of the picked element at the playhead, marked, and the rest as it is; an edit of what the
    /// clip writes, with Record off, is keyed at the playhead, the document's own value untouched, and
    /// an edit of the rest is the document's. Let go of, the Inspector shows the document's again. An element's dopesheet has no Sprite row,
    /// and knows what its Animator moves.
    /// </summary>
    [Fact]
    public void TheInspectorShowsTheClipAtThePlayheadWhileTheCanvasHoldsIt()
    {
        (EditorViewModel editor, World world, ulong menu, ulong panel) = Opened();
        AnimationWindowViewModel window = editor.AnimationWindow;
        editor.Select(menu);
        Show(editor);
        Assert.True(window.Create());
        Show(editor);
        Show(editor);
        Show(editor);
        Assert.False(window.ShowsSprite);
        Assert.Equal(new HashSet<string> { string.Empty, "Panel" }, window.PathsMoved);

        // The panel's background, red at the start, keyed blue and half seen through half a second in.
        window.AddProperty(window.Animated[1], UiAnimation.All.Single(property => property.Name == "Background Color"));
        editor.Select(panel);
        Show(editor);
        window.SeekFrame(0.5f);
        Assert.True(window.SetValues([(0, 0f), (2, 1f), (3, 0.5f)]));
        ComponentId background = world.ComponentByName("BackgroundColor")!.Value;
        ChoiceViewModel Color() => Assert.Single(Assert.Single(editor.Inspector.Components, component => component.Name == "BackgroundColor").Choices);
        ChoiceViewModel Width() => Assert.Single(Assert.Single(editor.Inspector.Components, component => component.Name == "Node").Choices, choice => choice.Path == "width");
        static string Compact(string json) => json.Replace(" ", string.Empty, StringComparison.Ordinal);

        // Not held on the canvas: the document's own.
        Show(editor);
        Assert.False(Color().Animated);
        Assert.Contains("\"red\":1", Compact(Color().Value), StringComparison.Ordinal);

        // Held: the clip's at the playhead, marked; the width, which the clip does not write, as it is.
        window.Tick(0f, shown: true);
        Assert.True(window.Previewing);
        Show(editor);
        Assert.True(Color().Animated);
        Assert.Equal("""{"Srgba":{"red":0,"green":0,"blue":1,"alpha":0.5}}""", Compact(Color().Value));
        Assert.False(Width().Animated);
        Assert.Contains("\"Px\":100", Compact(Width().Value), StringComparison.Ordinal);
        window.SeekFrame(0f);
        Show(editor);
        Assert.True(Color().Animated);
        Assert.Contains("\"red\":1", Compact(Color().Value), StringComparison.Ordinal);

        // Edited with Record off: keyed at the playhead, the document's own red untouched; undone to the clip's blue.
        window.SeekFrame(0.5f);
        Show(editor);
        float At(string field) => window.Document!.Curves.Single(curve => curve.Field == field).Sample(0.5f);
        editor.Do(new ChoiceChange(panel, background, "0", Color().Value, Green, "background"));
        Assert.Contains("\"red\":1", Compact(world.ChoicesIn(panel, background)["0"]), StringComparison.Ordinal);
        Assert.Equal((0f, 1f, 0f, 1f), (At("BackgroundColor.r"), At("BackgroundColor.g"), At("BackgroundColor.b"), At("BackgroundColor.a")));
        editor.History.Undo.Execute(null);
        Assert.Equal((0f, 0f, 1f, 0.5f), (At("BackgroundColor.r"), At("BackgroundColor.g"), At("BackgroundColor.b"), At("BackgroundColor.a")));

        // The width, which the clip does not write: the document's.
        ComponentId node = world.ComponentByName("Node")!.Value;
        editor.Do(new ChoiceChange(panel, node, "width", Width().Value, """{"Px":120.0}""", "width"));
        Assert.Contains("\"Px\":120", Compact(world.ChoicesIn(panel, node)["width"]), StringComparison.Ordinal);
        Assert.DoesNotContain(window.Document!.Curves, curve => curve.Field == "Node.width");

        // Its scale too, a number the capture has as two: the clip's at the playhead, marked; an edit
        // of it with Record off keyed, the panel's own untouched.
        window.AddProperty(window.Animated[1], UiAnimation.All.Single(property => property.Name == "Scale"));
        int scaleX = window.Document!.Curves.FindIndex(curve => curve.Field == "UiTransform.scale.x");
        Assert.True(window.SetValues([(scaleX, 2f)]));
        Show(editor);
        ComponentViewModel moved = Assert.Single(editor.Inspector.Components, component => component.Name == "UiTransform");
        FieldViewModel scale = Assert.Single(moved.Fields, field => field.Name == "scale");
        FieldValueViewModel x = Assert.Single(scale.Values, value => value.Label == "x");
        Assert.True(scale.Animated);
        Assert.Equal(2.0, x.Value);
        Assert.False(Assert.Single(moved.Fields, field => field.Name == "rotation").Animated);
        editor.Do(new FieldChange(new FieldEdit(panel, moved.Id, x.Offset, x.Kind, 2.0), new FieldEdit(panel, moved.Id, x.Offset, x.Kind, 3.0), "scale"));
        float Held()
        {
            byte[] bytes = new byte[world.LayoutOf(moved.Id)!.Size];
            world.ReadComponent(panel, moved.Id, bytes);
            return BitConverter.ToSingle(bytes, x.Offset);
        }

        Assert.Equal(1f, Held());
        Assert.Equal(3f, window.Document!.Curves[scaleX].Sample(window.Timeline.Time), 3);
        editor.History.Undo.Execute(null);
        Assert.Equal(2f, window.Document!.Curves[scaleX].Sample(window.Timeline.Time), 3);
        Assert.Equal(1f, Held());

        // Let go of: the document's again.
        window.Tick(0f, shown: false);
        Assert.False(window.Previewing);
        Show(editor);
        Assert.False(Color().Animated);
        Assert.Contains("\"red\":1", Compact(Color().Value), StringComparison.Ordinal);
    }

    /// <summary>An editor with <see cref="Menu"/> open on its own, as a document is; and its menu and its panel.</summary>
    private (EditorViewModel Editor, World World, ulong Menu, ulong Panel) Opened()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        SceneId scene = world.CreateScene();
        IReadOnlyList<ulong> made = SceneFile.Apply(world, SceneJson.Parse(Menu), scene).Entities;
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.EnterStage(new DocumentStage("ui/menu.ui", scene));
        Show(editor);
        return (editor, world, made[0], made[1]);
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
