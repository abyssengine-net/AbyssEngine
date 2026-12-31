using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A clip keying the values of the material a scene's object is drawn with in the Animation window:
/// Add Property lists them - Bevy's own surface's and a game's shader's, never a matrix - keyed from
/// what the material holds; the dopesheet groups each value's parts under its name, after the rest;
/// and while the clip is shown the Inspector shows its values tinted, an edit of one keys it and an
/// edit of any other is the material's own, never with the clip's values in it.
/// </summary>
public sealed class ClipMaterialTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            @hdr_color glow_color: vec4<f32>,
            @default(2) speed: f32,
            steps: i32,
            tilt: mat4x4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.glow_color;
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-clip-material-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ClipMaterialTests()
    {
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("shaders/glow.wgsl", Glow);
        Make("assets/materials/Glow.mat", """{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "speed": 3 } }""");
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

    private void Make(string path, string text)
    {
        string full = Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>An editor on a scene with a cube picked, a clip made for it and its Animator on it.</summary>
    private (EditorViewModel Editor, World World, ulong Cube) Animated()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Saver.Root = Assets;
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";
        Show(editor);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Cube, null));
        Show(editor);
        Show(editor);
        ulong cube = editor.Hierarchy.SelectedId;
        Assert.True(editor.AnimationWindow.Create());
        for (int frame = 0; frame < 3; frame++)
        {
            Show(editor);
        }

        return (editor, world, cube);
    }

    /// <summary>Draws <paramref name="cube"/> with <paramref name="material"/>, as a system's buffer gives one.</summary>
    private static void Draw(World world, ulong cube, MaterialId material)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetMaterial(cube, material);
        world.Apply(commands);
    }

    /// <summary>Writes curves into the window's clip file, as a person's own edit of it, and shows it at <paramref name="time"/>.</summary>
    private void Keyed(EditorViewModel editor, float time, params ClipCurve[] curves)
    {
        AnimationWindowViewModel window = editor.AnimationWindow;
        string file = Path.Combine(Assets, window.Clip!.Path);
        AnimationClipDocument written = AnimationClipDocument.Parse(File.ReadAllText(file));
        written.Curves.AddRange(curves);
        File.WriteAllText(file, written.Text());
        editor.AnimationClipSaved(window.Clip.Path);
        window.SeekFrame(time);
        window.Tick(0f, shown: true);
        Show(editor);
        Show(editor);
    }

    private static ClipCurve Curve(AnimationWindowViewModel window, string field) =>
        window.Document!.Curves.Single(curve => curve.Field == field);

    /// <summary>
    /// Bevy's own surface's values a clip keys, as <c>Shaders.Standard</c> names them; where it cuts
    /// out, where it cuts too. A field names a value and its part as the engine reads one; a color,
    /// with an alpha or with none as an emissive one, is picked as a color in the dopesheet.
    /// </summary>
    [Fact]
    public void AMaterialsValuesAreNamedAsGameCodeNamesThem()
    {
        Assert.Equal(
            ["Color", "Emissive", "Metallic", "Roughness", "Reflectance", "Tiling", "Offset"],
            MaterialAnimation.Standard(AlphaMode.Opaque).Select(value => value.Name));
        Assert.Contains("Alpha Cutoff", MaterialAnimation.Standard(AlphaMode.Mask).Select(value => value.Name));
        UiProperty color = MaterialAnimation.Standard(AlphaMode.Opaque)[0];
        Assert.Equal("Material", color.Component);
        Assert.Equal(["Material.color.r", "Material.color.g", "Material.color.b", "Material.color.a"], color.Fields);
        UiProperty emissive = MaterialAnimation.Standard(AlphaMode.Opaque)[1];
        Assert.Equal(["Material.emissive.r", "Material.emissive.g", "Material.emissive.b"], emissive.Fields);
        UiProperty tiling = MaterialAnimation.Standard(AlphaMode.Opaque)[5];
        Assert.Equal(["Material.tiling.x", "Material.tiling.y"], tiling.Fields);
        Assert.True(color.IsColor);
        Assert.True(emissive.IsColor);
        Assert.False(tiling.IsColor);
        Assert.False(new UiProperty("Tint", "Sprite", ["Sprite.tint.r", "Sprite.tint.g", "Sprite.tint.b"]).IsColor);

        Assert.Equal(("speed", (int?)null), MaterialAnimation.Split("Material.speed"));
        Assert.Equal(("color", (int?)1), MaterialAnimation.Split("Material.color.g"));
        Assert.Equal(("tiling", (int?)3), MaterialAnimation.Split("Material.tiling.w"));
        Assert.Null(MaterialAnimation.Split("Material.color.q"));
        Assert.Null(MaterialAnimation.Split("Material."));
        Assert.Null(MaterialAnimation.Split("Sprite.color.r"));
        Assert.True(SceneAnimation.Rank("Material.speed") > SceneAnimation.Rank(BlendShapes.FieldOf("Smile")));
    }

    /// <summary>
    /// Add Property lists the values of Bevy's own surface the cube is drawn with, under Material, and
    /// one added is keyed from what the material holds, a color linear; the dopesheet shows each value
    /// by its name after the rest, a color's channels under it in their order.
    /// </summary>
    [Fact]
    public void AddPropertyListsTheValuesOfTheMaterialAnObjectIsDrawnWith()
    {
        (EditorViewModel editor, World world, ulong cube) = Animated();
        MaterialId material = world.MaterialOf(cube)!.Value;
        world.UpdateMaterial(material, world.SpecOf(material) with { BaseColor = new Color(0.25f, 1f, 1f), Metallic = 0.5f });
        AnimationWindowViewModel window = editor.AnimationWindow;
        window.PropertyChoices();
        IReadOnlyList<PropertyChoice> choices = window.PropertyChoices();

        IReadOnlyList<PropertyChoice> materials = [.. choices.Where(choice => choice.Component == MaterialAnimation.Component)];
        Assert.Equal(["Color", "Emissive", "Metallic", "Roughness", "Reflectance", "Tiling", "Offset"], materials.Select(choice => choice.Name));
        Assert.Equal(choices.Count, choices.Select(choice => choice.Key).Distinct().Count());

        window.Add(materials.Single(choice => choice.Name == "Metallic"));
        window.Add(materials.Single(choice => choice.Name == "Color"));
        window.Add(choices.Single(choice => choice.Name == "Position"));
        Assert.Equal(0.5f, Curve(window, "Material.metallic").Keys[0].Value);
        Assert.Equal([0.25f, 1f, 1f, 1f], new[] { "r", "g", "b", "a" }.Select(part => Curve(window, $"Material.color.{part}").Keys[0].Value));

        // After the place, each value by its name; a color folded over its channels, r first.
        IReadOnlyList<SheetRow> rows = [.. window.Rows.Where(row => row.Kind == SheetRowKind.Property)];
        Assert.Equal(["Position", "Material Color", "Material Metallic"], rows.Select(row => row.Label));
        SheetRow color = rows[1];
        Assert.True(color.Foldable);
        Assert.Equal(["Material.color.r", "Material.color.g", "Material.color.b", "Material.color.a"], color.Curves.Select(at => window.Document!.Curves[at].Field));
        Assert.Contains("Material.metallic", File.ReadAllText(Path.Combine(Assets, window.Clip!.Path)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A cube drawn with a game's shader: Add Property lists its values by their names as words, a
    /// color's channels and a whole number among them, never its matrix; one added is keyed from what
    /// the material holds.
    /// </summary>
    [Fact]
    public void AddPropertyListsTheValuesOfAGamesShaderButAMatrix()
    {
        (EditorViewModel editor, World world, ulong cube) = Animated();
        Draw(world, cube, world.CreateMaterial(world.LoadShader("glow.wgsl")));
        Show(editor);
        AnimationWindowViewModel window = editor.AnimationWindow;
        window.PropertyChoices();
        IReadOnlyList<PropertyChoice> materials = [.. window.PropertyChoices().Where(choice => choice.Component == MaterialAnimation.Component)];

        Assert.Equal(["Glow Color", "Speed", "Steps"], materials.Select(choice => choice.Name));
        Assert.Equal(["Material.glow_color.r", "Material.glow_color.g", "Material.glow_color.b", "Material.glow_color.a"], materials[0].Property!.Fields);
        window.Add(materials[1]);
        Assert.Equal(2f, Curve(window, "Material.speed").Keys[0].Value);

        // One channel keyed alone is named by it.
        window.Add(materials[0]);
        Assert.True(window.RemoveRow(window.Rows.Single(row => row.Label == "Material Glow Color")));
        Keyed(editor, 0f, new ClipCurve("Material.glow_color.g", false, [new CurveKey(0f, 0.5f)]));
        Assert.Contains(window.Rows, row => row.Label == "Material Glow Color g" && !row.Foldable);
    }

    /// <summary>
    /// While the clip is shown, the Inspector shows the value of Bevy's own surface it keys at the
    /// playhead, tinted; an edit of it is keyed, the material untouched; an edit of a value it does not
    /// key is the material's own, without the clip's value in it, and undone so.
    /// </summary>
    [Fact]
    public void ASurfacesValueTheClipKeysIsShownAndKeyedInTheInspector()
    {
        (EditorViewModel editor, World world, ulong cube) = Animated();
        MaterialId material = world.MaterialOf(cube)!.Value;
        Keyed(
            editor,
            0.25f,
            new ClipCurve("Material.metallic", false, [new CurveKey(0f, 0f), new CurveKey(0.5f, 1f)]),
            new ClipCurve("Material.color.r", false, [new CurveKey(0f, 0.5f)]));
        AnimationWindowViewModel window = editor.AnimationWindow;

        MaterialViewModel shown = editor.Inspector.Material!;
        FieldViewModel Row(string name) => shown.Fields.Single(field => field.Name == name);
        Assert.Equal(0.5, Row("metallic").Values[0].Value, 3);
        Assert.True(Row("metallic").Animated);
        Assert.False(Row("perceptual_roughness").Animated);
        Assert.True(shown.ColorOf("base_color")!.Animated);
        // Keyed as a screen shows it, the swatch's light what that is.
        Assert.Equal(ColorSpace.ToLinear(0.5), shown.ColorOf("base_color")!.Value.R, 3);
        Assert.False(shown.ColorOf("emissive")!.Animated);
        Assert.Equal(0f, world.SpecOf(material).Metallic);

        // The value keyed, at the playhead: the material's own as it was.
        Row("metallic").Values[0].Value = 0.75;
        Assert.Equal([0f, 0.75f, 1f], Curve(window, "Material.metallic").Keys.Select(key => key.Value));
        Assert.Equal(0f, world.SpecOf(material).Metallic);
        Show(editor);
        Assert.Equal(0.75, Row("metallic").Values[0].Value, 3);

        // Another, the material's own, the clip's metallic and red never in it.
        Row("perceptual_roughness").Values[0].Value = 0.9;
        MaterialSpec own = world.SpecOf(material);
        Assert.Equal((0.9f, 0f, 1f), (own.PerceptualRoughness, own.Metallic, own.BaseColor.R));
        editor.History.Undo.Execute();
        own = world.SpecOf(material);
        Assert.Equal((0.5f, 0f, 1f), (own.PerceptualRoughness, own.Metallic, own.BaseColor.R));
        Assert.Equal(0.75f, Curve(window, "Material.metallic").Sample(0.25f));
    }

    /// <summary>
    /// A value of a game's shader the clip keys is shown and keyed as a surface's; with Record on, a
    /// whole number it does not key is keyed too, a curve made for it; a material file picked in the
    /// Project panel is the material itself, never tinted or keyed.
    /// </summary>
    [Fact]
    public void AShadersValueIsKeyedButInAMaterialFile()
    {
        (EditorViewModel editor, World world, ulong cube) = Animated();
        MaterialId material = world.LoadMaterial("materials/Glow.mat");
        Draw(world, cube, material);
        Show(editor);
        Keyed(editor, 0.25f, new ClipCurve("Material.speed", false, [new CurveKey(0f, 4f), new CurveKey(0.5f, 8f)]));
        AnimationWindowViewModel window = editor.AnimationWindow;

        ShadedMaterialViewModel shaded = editor.Inspector.Material!.Shaded!;
        FieldViewModel Row(string name) => shaded.Fields.Single(field => field.Name == name);
        Assert.Equal(6, Row("speed").Values[0].Value, 3);
        Assert.True(Row("speed").Animated);
        Assert.False(Row("steps").Animated);
        Assert.False(shaded.ColorOf("glow_color")!.Animated);

        Row("speed").Values[0].Value = 7;
        Assert.Equal([4f, 7f, 8f], Curve(window, "Material.speed").Keys.Select(key => key.Value));
        Assert.Equal(3f, world.GetFloat(material, "speed"));

        // Record on: a value the clip had no curve of keyed too, from what it held at the start.
        Assert.True(window.SetRecording(true));
        Row("steps").Values[0].Value = 5;
        Assert.Equal([(0f, 0f), (0.25f, 5f)], Curve(window, "Material.steps").Keys.Select(key => (key.Time, key.Value)));
        Assert.Equal(0, world.GetInt(material, "steps"));
        Assert.False(window.SetRecording(false));

        // The file, picked: its own values, edited as ever, the clip left as it is.
        string clipFile = Path.Combine(Assets, window.Clip!.Path);
        string clip = File.ReadAllText(clipFile);
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/materials")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/materials/Glow.mat");
        Show(editor);
        ShadedMaterialViewModel filed = Assert.IsType<MaterialFileViewModel>(editor.Inspector.File).Material!.Shaded!;
        FieldViewModel speed = filed.Fields.Single(field => field.Name == "speed");
        Assert.Equal(3, speed.Values[0].Value, 3);
        Assert.False(speed.Animated);
        speed.Values[0].Value = 9;
        Assert.Equal(9f, world.GetFloat(material, "speed"));
        Assert.Equal(clip, File.ReadAllText(clipFile));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
