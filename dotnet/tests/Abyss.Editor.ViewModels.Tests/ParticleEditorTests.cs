using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Particle Emitter's Inspector: its sections and modules, a number's and a color's kinds made
/// from what they were, curves and gradients written in order, a module put on as it starts and taken
/// off, a part of a module written alone, bursts added, changed and taken away, every edit of every
/// emitter picked; and its curves drawn as the engine works them out.
/// </summary>
public sealed class ParticleEditorTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    private const string White = """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}""";

    private static readonly ChoiceVariant[] Numbers =
    [
        new("Constant", """{"Constant":0.0}"""),
        new("RandomBetween", """{"RandomBetween":{"min":0.0,"max":0.0}}"""),
        new("Curve", """{"Curve":{"keys":[]}}"""),
        new("RandomBetweenCurves", """{"RandomBetweenCurves":{"min":{"keys":[]},"max":{"keys":[]}}}"""),
    ];

    private static readonly ChoiceVariant[] Colors =
    [
        new("Constant", $$"""{"Constant":{{White}}}"""),
        new("RandomBetween", "{\"RandomBetween\":{\"a\":" + White + ",\"b\":" + White + "}}"),
        new("Gradient", """{"Gradient":{"keys":[]}}"""),
        new("RandomBetweenGradients", """{"RandomBetweenGradients":{"a":{"keys":[]},"b":{"keys":[]}}}"""),
    ];

    private static ChoiceVariant[] Optional(string some) => [new("None", "null"), new("Some", some)];

    /// <summary>The axes a 3D number holds besides the one it is, each a number of one.</summary>
    private static string Axes(string first, string second) => $$$"""{"{{{first}}}":{"Constant":1.0},"{{{second}}}":{"Constant":1.0}}""";

    /// <summary>An emitter's snapshot, every value as the engine starts one but where <paramref name="values"/> says: an enum's JSON, or a field's number.</summary>
    private static ComponentSnapshot Emitter(Dictionary<string, string>? values = null)
    {
        string Of(string path, string value) => values?.GetValueOrDefault(path) ?? value;
        double Number(string field, double value) =>
            values?.GetValueOrDefault(field) is { } text ? double.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : value;
        ChoiceSnapshot Choice(string path, ChoiceVariant[] variants, string value) => new(new ComponentChoice(path, variants), Of(path, value));

        return Snapshots.Described(
            30,
            ParticleEmitterEditor.Component,
            96,
            Snapshots.Field("duration", 0, 5d),
            Snapshots.Field("looping", 4, 1d, FieldKind.Bool),
            Snapshots.Field("prewarm", 5, 0d, FieldKind.Bool),
            Snapshots.Field("simulation_speed", 8, 1d),
            Snapshots.Field("max_particles", 12, 1000d, FieldKind.U32),
            Snapshots.Field("play_on_awake", 16, 1d, FieldKind.Bool),
            Snapshots.Field("randomize_direction", 20, 0d),
            Snapshots.Field("flat", 24, Number("flat", 0d), FieldKind.Bool),
            Snapshots.Field("speed_scale", 28, 0d),
            Snapshots.Field("length_scale", 32, 2d),
            Snapshots.Field("sorting_layer", 36, 0d, FieldKind.U32),
            Snapshots.Field("order_in_layer", 40, 0d, FieldKind.I32),
            Snapshots.Field("collides_with", 44, Number("collides_with", 4294967295d), FieldKind.U32),
            Snapshots.Field("influenced_by", 48, Number("influenced_by", 4294967295d), FieldKind.U32)) with
        {
            Choices =
            [
                Choice("start_delay", Numbers, """{"Constant":0.0}"""),
                Choice("start_lifetime", Numbers, """{"Constant":5.0}"""),
                Choice("start_speed", Numbers, """{"Constant":5.0}"""),
                Choice("start_size", Numbers, """{"Constant":1.0}"""),
                Choice("start_size_3d", Optional(Axes("y", "z")), "null"),
                Choice("start_rotation", Numbers, """{"Constant":0.0}"""),
                Choice("start_rotation_3d", Optional(Axes("x", "y")), "null"),
                Choice("start_color", Colors, $$"""{"Constant":{{White}}}"""),
                Choice("gravity", Numbers, """{"Constant":0.0}"""),
                Choice("simulation_space", [new("Local", "\"Local\""), new("World", "\"World\"")], "\"Local\""),
                Choice("rate_over_time", Numbers, """{"Constant":10.0}"""),
                Choice("rate_over_distance", Numbers, """{"Constant":0.0}"""),
                Choice("bursts", [], "[]"),
                Choice("shape", [new("Cone", """{"Cone":{"angle":25.0,"radius":1.0,"thickness":1.0}}""")], """{"Cone":{"angle":25.0,"radius":1.0,"thickness":1.0}}"""),
                Choice("velocity_over_lifetime", Optional(ParticleModuleRow.StartingAxes), "null"),
                Choice("force_over_lifetime", Optional(ParticleModuleRow.StartingAxes), "null"),
                Choice("color_over_lifetime", Optional(ParticleModuleRow.StartingFade), "null"),
                Choice("size_over_lifetime", Optional(ParticleModuleRow.StartingShrink), "null"),
                Choice("size_over_lifetime_3d", Optional(Axes("y", "z")), "null"),
                Choice("rotation_over_lifetime", Optional(ParticleModuleRow.StartingTurn), "null"),
                Choice("rotation_over_lifetime_3d", Optional(Axes("x", "y")), "null"),
                Choice("noise", Optional(ParticleModuleRow.StartingNoise), "null"),
                Choice("collision", Optional(ParticleModuleRow.StartingCollision), "null"),
                Choice("external_forces", Optional(ParticleModuleRow.StartingExternalForces), "null"),
                Choice("sub_emitter", Optional(ParticleModuleRow.StartingSubEmitter), "null"),
                Choice("trails", Optional(ParticleModuleRow.StartingTrails), "null"),
                Choice("blending", [new("Alpha", "\"Alpha\""), new("Additive", "\"Additive\"")], "\"Alpha\""),
                Choice("texture_sheet", Optional(ParticleModuleRow.StartingSheet), "null"),
                Choice(
                    "render_mode",
                    [new("Billboard", "\"Billboard\""), new("Stretched", "\"Stretched\""), new("HorizontalBillboard", "\"HorizontalBillboard\""), new("VerticalBillboard", "\"VerticalBillboard\""), new("Mesh", "\"Mesh\"")],
                    "\"Billboard\""),
                Choice(ParticleEmitterEditor.Texture, [], "null"),
                Choice(ParticleEmitterEditor.Material, [], "null"),
                Choice(ParticleEmitterEditor.Mesh, [], "null"),
                Choice(ParticleEmitterEditor.TrailTexture, [], "null"),
                Choice(ParticleEmitterEditor.TrailMaterial, [], "null"),
            ],
        };
    }

    private static InspectorViewModel Inspecting(Dictionary<string, string>? values = null, Dictionary<string, string>? other = null)
    {
        var inspector = new InspectorViewModel();
        if (other is not null)
        {
            inspector.Inspect(A, [B]);
        }

        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [Emitter(values)]) with
        {
            Also = other is null ? [] : [new InspectionSnapshot(1, B, 2, 0, [], [Emitter(other)])],
        });
        return inspector;
    }

    private static IReadOnlyList<InspectorRow> Rows(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Particle Emitter").Rows!;

    /// <summary>The rows, each shown only while it is for something as the row it shows.</summary>
    private static IEnumerable<InspectorRow> Unwrapped(InspectorViewModel inspector) =>
        Rows(inspector).Select(row => row is ShownWhileRow shown ? shown.Inner : row);

    private static TRow Row<TRow>(InspectorViewModel inspector, string code)
        where TRow : InspectorRow => Unwrapped(inspector).OfType<TRow>().Single(row => row.Code == code);

    private static List<(string Path, string After)> Written(InspectorViewModel inspector)
    {
        List<(string, string)> written = [];
        inspector.Changed += change =>
        {
            foreach (Change each in change is ManyChange many ? many.Changes : [change])
            {
                if (each is ChoiceChange chosen)
                {
                    written.Add((chosen.Path, chosen.After));
                }
            }
        };

        return written;
    }

    /// <summary>
    /// The emitter is shown in its sections — Main, Emission, Shape, a heading for each module, and
    /// Renderer — its numbers and colors by their kinds, each module off.
    /// </summary>
    [Fact]
    public void TheEmitterIsShownInItsSectionsAndModules()
    {
        InspectorViewModel inspector = Inspecting();
        IReadOnlyList<InspectorRow> rows = Rows(inspector);

        Assert.Equal(["Main", "Emission", "Shape", "Sub Emitters", "Renderer"], rows.OfType<GroupRow>().Select(group => group.Label));
        Assert.Equal(
            ["Velocity over Lifetime", "Force over Lifetime", "Color over Lifetime", "Size over Lifetime", "Rotation over Lifetime", "Noise", "Collision", "External Forces", "Sub Emitter", "Trails", "Texture Sheet Animation"],
            rows.OfType<ParticleModuleRow>().Select(module => module.Label));
        Assert.All(rows.OfType<ParticleModuleRow>(), module => Assert.False(module.On));
        ParticleNumberRow size = Row<ParticleNumberRow>(inspector, "start_size");
        Assert.Equal(("Constant", 1f, true), (size.Mode, size.Constant, size.There));
        Assert.Equal("Constant", rows.OfType<ParticleColorRow>().Single(row => row.Code == "start_color").Mode);
        Assert.False(Row<ParticleNumberRow>(inspector, "size_over_lifetime").There, "a module off holds nothing");
    }

    /// <summary>
    /// The Renderer: its render mode; Speed Scale and Length Scale shown while it is stretched; its
    /// texture as a slot, the soft dot while it holds nothing, taking an image or a shape and no slice;
    /// its blending; and its sorting layer and order shown while it is flat.
    /// </summary>
    [Fact]
    public void TheRendererShowsWhatItsModeAndFlatUse()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;

        InspectorViewModel billboard = Inspecting();
        IReadOnlyList<InspectorRow> rows = Rows(billboard);
        Assert.Equal("Render Mode", rows.OfType<ChoiceRow>().Single(row => row.Code == "render_mode").Label);
        Assert.False(Shown(billboard, "speed_scale") || Shown(billboard, "length_scale"));
        Assert.False(Shown(billboard, "sorting_layer") || Shown(billboard, "order_in_layer"));
        SpriteImageRow texture = Assert.IsType<SpriteImageRow>(rows.OfType<ShownWhileRow>().Single(row => row.Code == ParticleEmitterEditor.Texture).Inner);
        Assert.True(Shown(billboard, ParticleEmitterEditor.Texture) && Shown(billboard, "blending") && Shown(billboard, ParticleEmitterEditor.Material));
        Assert.Equal(("Texture", ParticleEmitterEditor.Texture, "Soft Dot", false), (texture.Label, texture.Code, texture.Empty, texture.Slices));
        Assert.Equal(string.Empty, texture.Key);

        List<(string Path, string After)> written = Written(billboard);
        texture.Set("effects/spark.png");
        Assert.Equal((ParticleEmitterEditor.Texture, """{"image":"effects/spark.png"}"""), written[^1]);
        texture.Set("Circle");
        Assert.Equal("""{"shape":"Circle"}""", written[^1].After);

        InspectorViewModel stretched = Inspecting(new() { ["render_mode"] = "\"Stretched\"" });
        Assert.True(Shown(stretched, "speed_scale") && Shown(stretched, "length_scale"));

        InspectorViewModel flat = Inspecting(new() { ["flat"] = "1" });
        Assert.True(Shown(flat, "sorting_layer") && Shown(flat, "order_in_layer"));
        Assert.False(Shown(flat, ParticleEmitterEditor.Material), "flat, drawn by a 2D camera, which draws no material file");

        // A material file in place of the texture and its blending, and none again.
        InspectorViewModel drawn = Inspecting(new() { [ParticleEmitterEditor.Material] = """{"material":"effects/smoke.mat","guid":"x"}""" });
        Assert.False(Shown(drawn, ParticleEmitterEditor.Texture) || Shown(drawn, "blending"));
        ParticleMaterialRow material = Assert.IsType<ParticleMaterialRow>(Rows(drawn).OfType<ShownWhileRow>().Single(row => row.Code == ParticleEmitterEditor.Material).Inner);
        Assert.Equal("effects/smoke.mat", material.Key);
        List<(string Path, string After)> made = Written(drawn);
        material.Set(string.Empty);
        Assert.Equal((ParticleEmitterEditor.Material, "null"), made[^1]);
        material.Set("effects/fire.mat");
        Assert.Equal("""{"material":"effects/fire.mat"}""", made[^1].After);
        Assert.True(Shown(Inspecting(new() { ["flat"] = "1", [ParticleEmitterEditor.Material] = """{"material":"effects/smoke.mat"}""" }), ParticleEmitterEditor.Texture), "flat, the texture whatever the material");
    }

    /// <summary>
    /// Texture Sheet Animation: put on as it starts, two tiles by two gone through evenly once; its
    /// tiles whole numbers, never fewer than one; its Row shown while it goes through a single row.
    /// </summary>
    [Fact]
    public void ASheetsTilesAreWholeNumbersAndItsRowShownForASingleRow()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;

        InspectorViewModel inspector = Inspecting(new() { ["texture_sheet"] = ParticleModuleRow.StartingSheet });
        List<(string Path, string After)> written = Written(inspector);
        IReadOnlyList<InspectorRow> rows = Rows(inspector);
        PartNumberRow across = rows.OfType<PartNumberRow>().Single(row => row.Code == "texture_sheet.tiles_x");
        Assert.Equal((2f, true), (across.Value, across.Whole));
        across.Set(2.6f);
        Assert.Equal(3, JsonNode.Parse(written[^1].After)!["tiles_x"]!.GetValue<long>());
        across.Set(-4f);
        Assert.Equal(1, JsonNode.Parse(written[^1].After)!["tiles_x"]!.GetValue<long>());

        ShownWhileRow row = rows.OfType<ShownWhileRow>().Single(each => each.Code == "texture_sheet.row");
        Assert.False(row.Shown);
        Assert.True(Rows(Inspecting(new() { ["texture_sheet"] = ParticleModuleRow.StartingSheet.Replace("WholeSheet", "SingleRow", StringComparison.Ordinal) }))
            .OfType<ShownWhileRow>().Single(each => each.Code == "texture_sheet.row").Shown);

        PartChoiceRow time = rows.OfType<PartChoiceRow>().Single(each => each.Code == "texture_sheet.time_mode");
        Assert.Equal(("Lifetime", "FPS"), (time.Variant, time.NameOf("Fps")));
        Assert.True(Shown(inspector, "texture_sheet.frame_over_time") && Shown(inspector, "texture_sheet.cycles"));
        Assert.False(Shown(inspector, "texture_sheet.fps"));
        InspectorViewModel fps = Inspecting(new() { ["texture_sheet"] = ParticleModuleRow.StartingSheet.Replace("\"Lifetime\"", "\"Fps\"", StringComparison.Ordinal) });
        Assert.True(Shown(fps, "texture_sheet.fps"));
        Assert.False(Shown(fps, "texture_sheet.frame_over_time") || Shown(fps, "texture_sheet.cycles"));
        Assert.Equal(30f, Assert.IsType<PartNumberRow>(Rows(fps).OfType<ShownWhileRow>().Single(each => each.Code == "texture_sheet.fps").Inner).Value);

        ParticleNumberRow frames = Assert.IsType<ParticleNumberRow>(rows.OfType<ShownWhileRow>().Single(each => each.Code == "texture_sheet.frame_over_time").Inner);
        Assert.Equal([ParticleKeyMode.Linear, ParticleKeyMode.Linear], frames.Curve.Select(key => key.Mode));
        Assert.Equal(0.25f, ParticleCurves.At(frames.Curve, 0.25f), 5);
    }

    /// <summary>
    /// A number made another kind is made from what it is: a constant two numbers of it, two numbers a
    /// curve rising from the least to the most, a curve a constant of where it starts, and a curve two
    /// of it; a curve given keys out of order writes them in order.
    /// </summary>
    [Fact]
    public void ANumbersKindIsMadeFromWhatItIs()
    {
        InspectorViewModel inspector = Inspecting(new() { ["start_size"] = """{"Constant":2.0}""" });
        List<(string Path, string After)> written = Written(inspector);
        Row<ParticleNumberRow>(inspector, "start_size").SetMode("RandomBetween");
        Assert.Equal(("start_size", """{"RandomBetween":{"min":2,"max":2}}"""), written[^1]);

        inspector = Inspecting(new() { ["start_size"] = """{"RandomBetween":{"min":1.0,"max":3.0}}""" });
        written = Written(inspector);
        ParticleNumberRow size = Row<ParticleNumberRow>(inspector, "start_size");
        Assert.Equal((1f, 3f), size.Range);
        size.SetMode("Curve");
        Assert.Equal([new ParticleKey(0f, 1f), new ParticleKey(1f, 3f)], ParticleNumberRow.KeysOf(JsonNode.Parse(written[^1].After)!["Curve"]));
        size.SetMode("Constant");
        Assert.Equal("""{"Constant":1}""", written[^1].After);

        inspector = Inspecting(new() { ["start_size"] = """{"Curve":{"keys":[{"time":0.0,"value":1.0},{"time":1.0,"value":0.0}]}}""" });
        written = Written(inspector);
        size = Row<ParticleNumberRow>(inspector, "start_size");
        Assert.Equal([new ParticleKey(0f, 1f), new ParticleKey(1f, 0f)], size.Curve);
        size.SetMode("RandomBetweenCurves");
        JsonNode both = JsonNode.Parse(written[^1].After)!["RandomBetweenCurves"]!;
        Assert.Equal(both["min"]!.ToJsonString(), both["max"]!.ToJsonString());

        inspector = Inspecting(new() { ["start_size"] = """{"Curve":{"keys":[]}}""" });
        written = Written(inspector);
        Row<ParticleNumberRow>(inspector, "start_size").SetCurve([new ParticleKey(1f, 4f), new ParticleKey(0f, 2f), new ParticleKey(0.5f, 3f)]);
        Assert.Equal([0f, 0.5f, 1f], ParticleNumberRow.KeysOf(JsonNode.Parse(written[^1].After)!["Curve"]).Select(key => key.Time));
    }

    /// <summary>
    /// Between two curves, the most is written leaving the least as it was; and a curve's numbers are
    /// read as the engine reads them, the least and the most each its own.
    /// </summary>
    [Fact]
    public void TwoCurvesAreWrittenEachAlone()
    {
        InspectorViewModel inspector = Inspecting(new()
        {
            ["start_speed"] = """{"RandomBetweenCurves":{"min":{"keys":[{"time":0.0,"value":1.0}]},"max":{"keys":[{"time":0.0,"value":5.0}]}}}""",
        });
        List<(string Path, string After)> written = Written(inspector);
        ParticleNumberRow speed = Row<ParticleNumberRow>(inspector, "start_speed");
        Assert.Equal([new ParticleKey(0f, 1f)], speed.Curve);
        Assert.Equal([new ParticleKey(0f, 5f)], speed.MaxCurve);

        speed.SetCurve([new ParticleKey(0f, 9f)], most: true);
        JsonNode both = JsonNode.Parse(written[^1].After)!["RandomBetweenCurves"]!;
        Assert.Equal(1f, both["min"]!["keys"]![0]!["value"]!.GetValue<float>());
        Assert.Equal(9f, both["max"]!["keys"]![0]!["value"]!.GetValue<float>());
    }

    /// <summary>
    /// 3D Start Size gives a particle's size its axes apart, each starting as its size is, so nothing
    /// changes until one does: X its Start Size, Y and Z rows of their own in its place, Z only while
    /// it is drawn as a mesh; and none again. 3D Start Rotation, a turn about X and Y only a mesh has,
    /// is shown only while it is one, its axes starting unturned, Z its Start Rotation. Size and
    /// Rotation over Lifetime have Separate Axes the same way.
    /// </summary>
    [Fact]
    public void ThreeDBoxesGiveANumberItsAxesApart()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;
        static string Label(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code && row.Shown).Label;

        InspectorViewModel plain = Inspecting(new() { ["start_size"] = """{"Constant":2.0}""", ["start_rotation"] = """{"Constant":45.0}""" });
        ParticleAxesRow size = Row<ParticleAxesRow>(plain, "start_size_3d");
        Assert.Equal(("3D Start Size", false), (size.Label, size.On));
        Assert.True(Shown(plain, "start_size"));
        Assert.Equal("Start Size", Label(plain, "start_size"));
        Assert.False(Shown(plain, "start_size.x") || Shown(plain, "start_size_3d.y") || Shown(plain, "start_size_3d.z"));
        Assert.False(Shown(plain, "start_rotation_3d"), "a square turns on its face alone");

        List<(string Path, string After)> written = Written(plain);
        size.SetOn(true);
        Assert.Equal(("start_size_3d", """{"y":{"Constant":2.0},"z":{"Constant":2.0}}"""), written[^1]);

        InspectorViewModel apart = Inspecting(new() { ["start_size_3d"] = Axes("y", "z") });
        Assert.True(Row<ParticleAxesRow>(apart, "start_size_3d").On);
        Assert.False(Shown(apart, "start_size"));
        Assert.True(Shown(apart, "start_size.x") && Shown(apart, "start_size_3d.y"));
        Assert.Equal(("Start Size X", "Start Size Y"), (Label(apart, "start_size.x"), Label(apart, "start_size_3d.y")));
        Assert.False(Shown(apart, "start_size_3d.z"), "a square has no depth");
        written = Written(apart);
        Row<ParticleNumberRow>(apart, "start_size_3d.y").SetConstant(3f);
        JsonNode axes = JsonNode.Parse(written[^1].After)!;
        Assert.Equal(("start_size_3d", 3f, 1f), (written[^1].Path, axes["y"]!["Constant"]!.GetValue<float>(), axes["z"]!["Constant"]!.GetValue<float>()));
        Row<ParticleAxesRow>(apart, "start_size_3d").SetOn(false);
        Assert.Equal(("start_size_3d", "null"), written[^1]);

        InspectorViewModel mesh = Inspecting(new() { ["render_mode"] = "\"Mesh\"", ["start_size_3d"] = Axes("y", "z"), ["start_rotation"] = """{"Constant":45.0}""" });
        Assert.True(Shown(mesh, "start_size_3d.z") && Shown(mesh, "start_rotation_3d") && Shown(mesh, "start_rotation"));
        written = Written(mesh);
        Row<ParticleAxesRow>(mesh, "start_rotation_3d").SetOn(true);
        Assert.Equal(("start_rotation_3d", """{"x":{"Constant":0.0},"y":{"Constant":0.0}}"""), written[^1]);

        InspectorViewModel turned = Inspecting(new() { ["render_mode"] = "\"Mesh\"", ["start_rotation_3d"] = Axes("x", "y") });
        Assert.False(Shown(turned, "start_rotation"));
        Assert.True(Shown(turned, "start_rotation_3d.x") && Shown(turned, "start_rotation_3d.y") && Shown(turned, "start_rotation.z"));
        Assert.Equal("Start Rotation Z", Label(turned, "start_rotation.z"));
        InspectorViewModel square = Inspecting(new() { ["start_rotation_3d"] = Axes("x", "y") });
        Assert.True(Shown(square, "start_rotation") && !Shown(square, "start_rotation_3d.x"), "drawn as squares, the turn on their face");

        InspectorViewModel living = Inspecting(new() { ["render_mode"] = "\"Mesh\"", ["size_over_lifetime"] = ParticleModuleRow.StartingShrink, ["rotation_over_lifetime"] = ParticleModuleRow.StartingTurn });
        Assert.Equal("Separate Axes", Row<ParticleAxesRow>(living, "size_over_lifetime_3d").Label);
        Assert.Equal(("Size", "Angular Velocity"), (Label(living, "size_over_lifetime"), Label(living, "rotation_over_lifetime")));
        written = Written(living);
        Row<ParticleAxesRow>(living, "size_over_lifetime_3d").SetOn(true);
        JsonNode grown = JsonNode.Parse(written[^1].After)!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ParticleModuleRow.StartingShrink), grown["y"]) && JsonNode.DeepEquals(JsonNode.Parse(ParticleModuleRow.StartingShrink), grown["z"]), written[^1].After);
        Row<ParticleAxesRow>(living, "rotation_over_lifetime_3d").SetOn(true);
        Assert.Equal(("rotation_over_lifetime_3d", """{"x":{"Constant":0.0},"y":{"Constant":0.0}}"""), written[^1]);

        InspectorViewModel separate = Inspecting(new() { ["size_over_lifetime"] = ParticleModuleRow.StartingShrink, ["size_over_lifetime_3d"] = Axes("y", "z") });
        Assert.Equal(("X", "Y"), (Label(separate, "size_over_lifetime.x"), Label(separate, "size_over_lifetime_3d.y")));
        Assert.False(Shown(separate, "size_over_lifetime"));
    }

    /// <summary>
    /// Drawn as a mesh, the Renderer has a Mesh slot, shown only then: none, a built-in mesh by its
    /// name, a model's by its path, as the engine keeps each; with several picked, given to each.
    /// </summary>
    [Fact]
    public void TheMeshSlotIsShownWhileItIsDrawnAsAMesh()
    {
        static bool Shown(InspectorViewModel inspector) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == ParticleEmitterEditor.Mesh).Shown;

        Assert.False(Shown(Inspecting()));
        InspectorViewModel mesh = Inspecting(new() { ["render_mode"] = "\"Mesh\"" });
        Assert.True(Shown(mesh));
        ParticleMeshRow slot = Row<ParticleMeshRow>(mesh, ParticleEmitterEditor.Mesh);
        Assert.Equal(("Mesh", string.Empty), (slot.Label, slot.Key));

        List<(string Path, string After)> written = Written(mesh);
        slot.Set("Cube");
        Assert.Equal((ParticleEmitterEditor.Mesh, """{"shape":"Cube"}"""), written[^1]);
        slot.Set("models/rock.gltf#Mesh0/Primitive0");
        Assert.Equal("""{"mesh":"models/rock.gltf#Mesh0/Primitive0"}""", written[^1].After);

        InspectorViewModel model = Inspecting(new() { ["render_mode"] = "\"Mesh\"", [ParticleEmitterEditor.Mesh] = """{"mesh":"models/rock.gltf#Mesh0/Primitive0","guid":"x"}""" });
        slot = Row<ParticleMeshRow>(model, ParticleEmitterEditor.Mesh);
        Assert.Equal("models/rock.gltf#Mesh0/Primitive0", slot.Key);
        written = Written(model);
        slot.Set("models/rock.gltf#Mesh0/Primitive0");
        Assert.Empty(written);
        slot.Set(string.Empty);
        Assert.Equal((ParticleEmitterEditor.Mesh, "null"), written[^1]);
        Assert.Equal("Cube", ParticleMeshRow.KeyOf("""{"shape":"Cube"}"""));
        Assert.Equal(string.Empty, ParticleMeshRow.KeyOf("7"));

        InspectorViewModel two = Inspecting(new() { ["render_mode"] = "\"Mesh\"", [ParticleEmitterEditor.Mesh] = """{"shape":"Cube"}""" }, new() { ["render_mode"] = "\"Mesh\"" });
        slot = Row<ParticleMeshRow>(two, ParticleEmitterEditor.Mesh);
        Assert.True(slot.Mixed);
        written = Written(two);
        slot.Set("Sphere");
        Assert.Equal(2, written.Count(each => each == (ParticleEmitterEditor.Mesh, """{"shape":"Sphere"}""")));
    }

    /// <summary>
    /// External Forces, put on, is felt as hard as each field pushes, from fields on every layer: its
    /// Multiplier and its Influenced By, the layers whose fields it counts, inside it.
    /// </summary>
    [Fact]
    public void ExternalForcesHasItsMultiplierAndTheLayersItCounts()
    {
        Assert.Equal("""{"multiplier":1.0}""", ParticleModuleRow.StartingExternalForces);
        InspectorViewModel inspector = Inspecting(new() { ["external_forces"] = ParticleModuleRow.StartingExternalForces });
        List<string> codes = [.. Rows(inspector).Select(row => row.Code)];
        int module = codes.IndexOf("external_forces");
        Assert.Equal(["external_forces.multiplier", "influenced_by"], codes.Skip(module + 1).Take(2));
        Assert.Equal(2, Rows(inspector).OfType<ParticleModuleRow>().Single(row => row.Code == "external_forces").Count);
    }

    /// <summary>
    /// Collision meets the planes, or in World mode the colliders of a physics package: then, and only
    /// then, Collide With and Collides With are shown. Collide With is Auto, the package that suits the
    /// emitter — 2D drawn flat, 3D not — or one by its name, or one not installed by its id.
    /// </summary>
    [Fact]
    public void WorldCollisionNamesAPackageAndTheLayersItMeets()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;
        string world = ParticleModuleRow.StartingCollision.Replace("\"Planes\"", "\"World\"", StringComparison.Ordinal);

        InspectorViewModel planes = Inspecting(new() { ["collision"] = ParticleModuleRow.StartingCollision });
        Assert.Equal("Planes", Row<PartChoiceRow>(planes, "collision.mode").Variant);
        Assert.False(Shown(planes, "collision.collide_with") || Shown(planes, "collides_with"));

        InspectorViewModel meeting = Inspecting(new() { ["collision"] = world });
        Assert.True(Shown(meeting, "collision.collide_with") && Shown(meeting, "collides_with"));
        ParticleColliderRow collider = Row<ParticleColliderRow>(meeting, "collision.collide_with");
        ParticleColliderProvider[] installed = [new("abyss.physics2d", "Physics 2D", true), new("abyss.physics3d", "Physics 3D", false)];
        Assert.Equal((string.Empty, "Auto (Physics 3D)"), (collider.Id, collider.Shown(installed)));
        Assert.Equal("Auto (none installed)", collider.Shown([installed[0]]));

        List<(string Path, string After)> written = Written(meeting);
        collider.Set("abyss.physics2d");
        Assert.Equal("abyss.physics2d", JsonNode.Parse(written[^1].After)!["collide_with"]!.GetValue<string>());

        InspectorViewModel flat = Inspecting(new() { ["flat"] = "1", ["collision"] = world });
        Assert.Equal("Auto (Physics 2D)", Row<ParticleColliderRow>(flat, "collision.collide_with").Shown(installed));
        string missing = world.Replace("\"collide_with\":\"\"", "\"collide_with\":\"acme.physics\"", StringComparison.Ordinal);
        Assert.Equal("acme.physics (not installed)", Row<ParticleColliderRow>(Inspecting(new() { ["collision"] = missing }), "collision.collide_with").Shown(installed));
    }

    /// <summary>
    /// Sub Emitter: its box makes the emitter a sub-emitter, fired at deaths as it starts; its Trigger,
    /// Emit Probability — never below nought — each Inherit switch and Inherit Velocity written alone;
    /// and while it is on, Play On Awake and Prewarm are not shown, as a sub-emitter plays as it is
    /// fired alone. With several picked, a switch the others have the other way is mixed.
    /// </summary>
    [Fact]
    public void SubEmitterIsWrittenPartByPartAndHidesWhatASubEmitterDoesNotDo()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;

        InspectorViewModel plain = Inspecting();
        Assert.True(Shown(plain, "play_on_awake") && Shown(plain, "prewarm"));
        List<(string Path, string After)> written = Written(plain);
        Rows(plain).OfType<ParticleModuleRow>().Single(module => module.Code == "sub_emitter").SetOn(true);
        Assert.Equal(("sub_emitter", ParticleModuleRow.StartingSubEmitter), written[^1]);

        InspectorViewModel fired = Inspecting(new() { ["sub_emitter"] = ParticleModuleRow.StartingSubEmitter });
        Assert.False(Shown(fired, "play_on_awake") || Shown(fired, "prewarm"));
        Assert.Equal("Death", Row<PartChoiceRow>(fired, "sub_emitter.trigger").Variant);
        written = Written(fired);
        Row<PartChoiceRow>(fired, "sub_emitter.trigger").Choose("Birth");
        Assert.Equal(("sub_emitter", "Birth"), (written[^1].Path, JsonNode.Parse(written[^1].After)!["trigger"]!.GetValue<string>()));

        PartTicksRow inherit = Row<PartTicksRow>(fired, "sub_emitter.inherit");
        Assert.Equal(["Color", "Size", "Rotation", "Lifetime"], inherit.Ticks.Select(tick => tick.Label));
        Assert.True(inherit.There);
        Assert.False(inherit.On(1));
        inherit.Set(1, true);
        JsonNode sized = JsonNode.Parse(written[^1].After)!;
        Assert.Equal((true, false, false), (sized["inherit_size"]!.GetValue<bool>(), sized["inherit_color"]!.GetValue<bool>(), sized["inherit_lifetime"]!.GetValue<bool>()));
        inherit.Set(3, true);
        Assert.True(JsonNode.Parse(written[^1].After)!["inherit_lifetime"]!.GetValue<bool>());

        Row<PartNumberRow>(fired, "sub_emitter.inherit_velocity").Set(0.5f);
        Assert.Equal(0.5f, JsonNode.Parse(written[^1].After)!["inherit_velocity"]!.GetValue<float>());
        Row<PartNumberRow>(fired, "sub_emitter.probability").Set(-1f);
        Assert.Equal(0f, JsonNode.Parse(written[^1].After)!["probability"]!.GetValue<float>());

        string colored = ParticleModuleRow.StartingSubEmitter.Replace("\"inherit_color\":false", "\"inherit_color\":true", StringComparison.Ordinal);
        InspectorViewModel both = Inspecting(new() { ["sub_emitter"] = ParticleModuleRow.StartingSubEmitter }, new() { ["sub_emitter"] = colored });
        PartTicksRow mixed = Row<PartTicksRow>(both, "sub_emitter.inherit");
        Assert.Equal((true, false), (mixed.Mixed(0), mixed.Mixed(1)));
        Assert.False(Row<PartTicksRow>(Inspecting(), "sub_emitter.inherit").There, "a module off holds none of it");
    }

    /// <summary>
    /// Trails: Particle mode's own rows shown in it — Ratio, Lifetime, Minimum Vertex Distance, Die
    /// with Particles — and Ribbon Count in Ribbon mode; Tile Length while the texture is tiled. The
    /// Renderer's Trail Texture, the soft streak until given one, and Trail Material, while Trails is
    /// on, each offering Same as Particles and writing it so; the texture not shown while a material
    /// draws the trails.
    /// </summary>
    [Fact]
    public void TrailsShowWhatTheirModeUsesAndHaveTheirOwnSlots()
    {
        static bool Shown(InspectorViewModel inspector, string code) =>
            Rows(inspector).OfType<ShownWhileRow>().Single(row => row.Code == code).Shown;

        InspectorViewModel plain = Inspecting();
        Assert.False(Shown(plain, ParticleEmitterEditor.TrailTexture) || Shown(plain, ParticleEmitterEditor.TrailMaterial));

        InspectorViewModel behind = Inspecting(new() { ["trails"] = ParticleModuleRow.StartingTrails });
        Assert.All(["trails.ratio", "trails.lifetime", "trails.minimum_vertex_distance", "trails.die_with_particles"], code => Assert.True(Shown(behind, code), code));
        Assert.False(Shown(behind, "trails.ribbon_count") || Shown(behind, "trails.tile_length"));
        Assert.True(Shown(behind, ParticleEmitterEditor.TrailTexture) && Shown(behind, ParticleEmitterEditor.TrailMaterial));
        Assert.Equal(["Width", "Lifetime"], Row<PartTicksRow>(behind, "trails.size_affects").Ticks.Select(tick => tick.Label));

        string ribbon = ParticleModuleRow.StartingTrails
            .Replace("\"Particle\"", "\"Ribbon\"", StringComparison.Ordinal)
            .Replace("\"Stretch\"", "\"Tile\"", StringComparison.Ordinal);
        InspectorViewModel through = Inspecting(new() { ["trails"] = ribbon });
        Assert.True(Shown(through, "trails.ribbon_count") && Shown(through, "trails.tile_length"));
        Assert.False(Shown(through, "trails.ratio"));

        SpriteImageRow texture = Row<SpriteImageRow>(behind, ParticleEmitterEditor.TrailTexture);
        Assert.Equal(("Soft Streak", true, string.Empty), (texture.Empty, texture.OffersSame, texture.Key));
        List<(string Path, string After)> written = Written(behind);
        texture.Set(ParticleEmitterEditor.SameAsParticles);
        Assert.Equal((ParticleEmitterEditor.TrailTexture, """{"same":true}"""), written[^1]);
        ParticleMaterialRow material = Row<ParticleMaterialRow>(behind, ParticleEmitterEditor.TrailMaterial);
        Assert.True(material.OffersSame);
        material.Set(ParticleEmitterEditor.SameAsParticles);
        Assert.Equal((ParticleEmitterEditor.TrailMaterial, """{"same":true}"""), written[^1]);
        material.Set("effects/glow.mat");
        Assert.Equal((ParticleEmitterEditor.TrailMaterial, """{"material":"effects/glow.mat"}"""), written[^1]);

        InspectorViewModel same = Inspecting(new()
        {
            ["trails"] = ParticleModuleRow.StartingTrails,
            [ParticleEmitterEditor.TrailTexture] = """{"same":true}""",
            [ParticleEmitterEditor.TrailMaterial] = """{"material":"effects/glow.mat"}""",
        });
        Assert.Equal(ParticleEmitterEditor.SameAsParticles, Row<SpriteImageRow>(same, ParticleEmitterEditor.TrailTexture).Key);
        Assert.Equal("effects/glow.mat", Row<ParticleMaterialRow>(same, ParticleEmitterEditor.TrailMaterial).Key);
        Assert.False(Shown(same, ParticleEmitterEditor.TrailTexture), "a material draws them");
        InspectorViewModel drawnAsParticles = Inspecting(new()
        {
            ["trails"] = ParticleModuleRow.StartingTrails,
            [ParticleEmitterEditor.Material] = """{"material":"effects/smoke.mat"}""",
            [ParticleEmitterEditor.TrailMaterial] = """{"same":true}""",
        });
        Assert.Equal(ParticleEmitterEditor.SameAsParticles, Row<ParticleMaterialRow>(drawnAsParticles, ParticleEmitterEditor.TrailMaterial).Key);
        Assert.False(Shown(drawnAsParticles, ParticleEmitterEditor.TrailTexture), "the particles' material draws them");
        Assert.False(Row<SpriteImageRow>(plain, ParticleEmitterEditor.Texture).OffersSame);
    }

    /// <summary>
    /// Sub Emitters lists what the capture found under the emitter picked, each by name and what fires
    /// it, and is the list of one: none of it while several are picked. It knows the emitter, which one
    /// added is made under, and whether it is flat, as one added is too.
    /// </summary>
    [Fact]
    public void SubEmittersListsTheCapturesOfOneEmitter()
    {
        var inspector = new InspectorViewModel();
        SubEmitterSnapshot sparks = new(B, "Sparks", SubEmitterTrigger.Death);
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [Emitter()]) with { SubEmitters = [sparks] });
        SubEmittersRow row = Row<SubEmittersRow>(inspector, "sub_emitters");
        Assert.Equal([sparks], row.SubEmitters);
        Assert.Equal((A, true, false), (row.Emitter, row.Single, row.Flat));

        inspector.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [Emitter()]));
        Assert.Empty(Row<SubEmittersRow>(inspector, "sub_emitters").SubEmitters);
        Assert.True(Row<SubEmittersRow>(Inspecting(new() { ["flat"] = "1" }), "sub_emitters").Flat);
        Assert.False(Row<SubEmittersRow>(Inspecting(other: []), "sub_emitters").Single);
    }

    /// <summary>
    /// A module's box puts it on as it usually starts and takes it off; a part of a module — Y of
    /// Velocity over Lifetime, its Space — is written alone, the rest of the module as it was.
    /// </summary>
    [Fact]
    public void AModuleIsPutOnAndAPartOfItWrittenAlone()
    {
        InspectorViewModel inspector = Inspecting();
        List<(string Path, string After)> written = Written(inspector);
        Rows(inspector).OfType<ParticleModuleRow>().Single(module => module.Code == "size_over_lifetime").SetOn(true);
        Assert.Equal(("size_over_lifetime", ParticleModuleRow.StartingShrink), written[^1]);

        inspector = Inspecting(new() { ["velocity_over_lifetime"] = ParticleModuleRow.StartingAxes });
        written = Written(inspector);
        ParticleModuleRow velocity = Rows(inspector).OfType<ParticleModuleRow>().Single(module => module.Code == "velocity_over_lifetime");
        Assert.True(velocity.On);
        Row<ParticleNumberRow>(inspector, "velocity_over_lifetime.y").SetConstant(2f);
        JsonNode axes = JsonNode.Parse(written[^1].After)!;
        Assert.Equal(("velocity_over_lifetime", 2f, 0f, "Local"), (written[^1].Path, axes["y"]!["Constant"]!.GetValue<float>(), axes["x"]!["Constant"]!.GetValue<float>(), axes["space"]!.GetValue<string>()));

        Row<PartChoiceRow>(inspector, "velocity_over_lifetime.space").Choose("World");
        Assert.Equal("World", JsonNode.Parse(written[^1].After)!["space"]!.GetValue<string>());

        velocity.SetOn(false);
        Assert.Equal(("velocity_over_lifetime", "null"), written[^1]);

        // Collision: put on as it starts, and its bounce and kill speed written alone.
        inspector = Inspecting();
        written = Written(inspector);
        Rows(inspector).OfType<ParticleModuleRow>().Single(module => module.Code == "collision").SetOn(true);
        Assert.Equal(("collision", ParticleModuleRow.StartingCollision), written[^1]);
        inspector = Inspecting(new() { ["collision"] = ParticleModuleRow.StartingCollision });
        written = Written(inspector);
        Row<ParticleNumberRow>(inspector, "collision.bounce").SetConstant(0.5f);
        JsonNode met = JsonNode.Parse(written[^1].After)!;
        Assert.Equal((0.5f, 1f), (met["bounce"]!["Constant"]!.GetValue<float>(), met["radius_scale"]!.GetValue<float>()));
        Row<PartNumberRow>(inspector, "collision.min_kill_speed").Set(-3f);
        Assert.Equal(0f, JsonNode.Parse(written[^1].After)!["min_kill_speed"]!.GetValue<float>());
    }

    /// <summary>
    /// A color made a gradient is one of it from end to end; a gradient's keys are written in order,
    /// in sRGB; and a color written in linear light is read in sRGB.
    /// </summary>
    [Fact]
    public void AColorIsMadeAGradientAndItsKeysWrittenInOrder()
    {
        InspectorViewModel inspector = Inspecting();
        List<(string Path, string After)> written = Written(inspector);
        ParticleColorRow color = Row<ParticleColorRow>(inspector, "start_color");
        color.SetMode("Gradient");
        Assert.Equal([0f, 1f], ParticleColorRow.KeysOf(JsonNode.Parse(written[^1].After)!["Gradient"]).Select(key => key.Time));

        color.SetGradient([new GradientKey(1f, new Vector4(0f, 0f, 1f, 0f)), new GradientKey(0f, new Vector4(1f, 0f, 0f, 1f))]);
        IReadOnlyList<GradientKey> keys = ParticleColorRow.KeysOf(JsonNode.Parse(written[^1].After)!["Gradient"]);
        Assert.Equal([new GradientKey(0f, new Vector4(1f, 0f, 0f, 1f)), new GradientKey(1f, new Vector4(0f, 0f, 1f, 0f))], keys);

        Vector4 read = ParticleColorRow.ColorOf(JsonNode.Parse("""{"LinearRgba":{"red":0.5,"green":0.0,"blue":1.0,"alpha":0.25}}"""));
        Assert.Equal(0.7354f, read.X, 3);
        Assert.Equal(0f, read.Y);
        Assert.Equal(1f, read.Z, 4);
        Assert.Equal(0.25f, read.W);
    }

    /// <summary>
    /// A color's swatches are the Inspector's colors: the constant's, each of two, and a gradient key's,
    /// each set as the picker sets one, in linear light, and written in sRGB where it belongs.
    /// </summary>
    [Fact]
    public void AColorsSwatchesSetWhereEachBelongs()
    {
        InspectorViewModel inspector = Inspecting(new() { ["start_color"] = "{\"RandomBetween\":{\"a\":" + White + ",\"b\":" + White + "}}" });
        List<(string Path, string After)> written = Written(inspector);
        ParticleColorRow color = Row<ParticleColorRow>(inspector, "start_color");
        Assert.Equal(new LinearColor(1d, 1d, 1d, 1d), color.Swatch("a").Value);

        color.Swatch("b").Set(new LinearColor(ColorSpace.ToLinear(0.5d), 0d, 0d, 0.5d));
        JsonNode pair = JsonNode.Parse(written[^1].After)!["RandomBetween"]!;
        Assert.Equal(1f, pair["a"]!["Srgba"]!["red"]!.GetValue<float>());
        Assert.Equal(0.5f, pair["b"]!["Srgba"]!["red"]!.GetValue<float>(), 4);
        Assert.Equal(0.5f, pair["b"]!["Srgba"]!["alpha"]!.GetValue<float>());

        inspector = Inspecting(new() { ["start_color"] = "{\"Gradient\":{\"keys\":[{\"time\":0.0,\"color\":" + White + "},{\"time\":1.0,\"color\":" + White + "}]}}" });
        written = Written(inspector);
        Row<ParticleColorRow>(inspector, "start_color").Swatch("key0:1").Set(new LinearColor(0d, 0d, 1d, 1d));
        IReadOnlyList<GradientKey> keys = ParticleColorRow.KeysOf(JsonNode.Parse(written[^1].After)!["Gradient"]);
        Assert.Equal([Vector4.One, new Vector4(0f, 0f, 1f, 1f)], keys.Select(key => key.Color));
    }

    /// <summary>A burst added is thirty at the cycle's start; given cycles, it is repeated; taken away, it is gone.</summary>
    [Fact]
    public void BurstsAreAddedChangedAndTakenAway()
    {
        InspectorViewModel inspector = Inspecting();
        List<(string Path, string After)> written = Written(inspector);
        ParticleBurstsRow bursts = Rows(inspector).OfType<ParticleBurstsRow>().Single();
        bursts.Add();
        Assert.Equal(("bursts", """[{"Once":{"time":0,"count":30}}]"""), written[^1]);

        inspector = Inspecting(new() { ["bursts"] = written[^1].After });
        written = Written(inspector);
        bursts = Rows(inspector).OfType<ParticleBurstsRow>().Single();
        bursts.Set(0, bursts.Bursts[0] with { Cycles = 3, Interval = 0.25f });
        Assert.Equal("""[{"Repeated":{"time":0,"count":30,"cycles":3,"interval":0.25}}]""", written[^1].After);

        bursts.Remove(0);
        Assert.Equal("[]", written[^1].After);
    }

    /// <summary>With two emitters picked, an edit is made to each, by its own value, and where they differ it says so.</summary>
    [Fact]
    public void AnEditIsMadeToEveryEmitterPicked()
    {
        InspectorViewModel inspector = Inspecting(new() { ["start_size"] = """{"Constant":2.0}""" }, new() { ["start_size"] = """{"Constant":3.0}""" });
        List<(string Path, string After)> written = Written(inspector);
        ParticleNumberRow size = Row<ParticleNumberRow>(inspector, "start_size");
        Assert.True(size.Mixed);

        size.SetConstant(4f);
        Assert.Equal(2, written.Count(each => each == ("start_size", """{"Constant":4}""")));
    }

    /// <summary>
    /// A key's handles are written whole and read back as they were — its slopes, its weights and its
    /// mode — and a key a file leaves them out of is smooth, Auto, its weights a third.
    /// </summary>
    [Fact]
    public void AKeysHandlesAreWrittenAndReadWhole()
    {
        ParticleKey broken = new(0.25f, 2f) { InSlope = -1f, OutSlope = 3f, InWeight = 0.2f, OutWeight = 0.8f, Mode = ParticleKeyMode.Broken };
        JsonObject written = ParticleNumberRow.CurveOf([broken, new ParticleKey(1f, 0f)]);
        Assert.Equal([broken, new ParticleKey(1f, 0f)], ParticleNumberRow.KeysOf(written));
        Assert.Equal("Broken", written["keys"]![0]!["mode"]!.GetValue<string>());

        ParticleKey bare = Assert.Single(ParticleNumberRow.KeysOf(JsonNode.Parse("""{"keys":[{"time":0.5,"value":1.0}]}""")));
        Assert.Equal((ParticleKeyMode.Auto, ParticleKey.Third, ParticleKey.Third, 0f), (bare.Mode, bare.InWeight, bare.OutWeight, bare.OutSlope));
    }

    /// <summary>
    /// A curve on a grid made to go from another bottom to another top keeps its shape on it: each key
    /// where it was between the bottom and the top, its slopes steeper as the grid is taller, its time
    /// and weights as they were; both curves of two at once, as one change.
    /// </summary>
    [Fact]
    public void ACurveRescaledKeepsItsShapeOnTheGrid()
    {
        ParticleKey[] keys = [new(0f, 0f) { OutSlope = 2f, InSlope = 2f, OutWeight = 0.5f, Mode = ParticleKeyMode.Free }, new(0.5f, 0.25f), new(1f, 1f)];
        IReadOnlyList<ParticleKey> taller = ParticleCurves.Rescaled(keys, (0f, 1f), (4.2f, 10.2f));
        Assert.Equal([4.2f, 5.7f, 10.2f], taller.Select(key => MathF.Round(key.Value, 4)));
        Assert.Equal((12f, 12f, 0.5f, 0f), (taller[0].OutSlope, taller[0].InSlope, taller[0].OutWeight, taller[0].Time));
        for (float t = 0f; t <= 1f; t += 0.125f)
        {
            Assert.Equal(4.2f + (6f * ParticleCurves.At(keys, t)), ParticleCurves.At(taller, t), 3);
        }

        Assert.Same(keys, ParticleCurves.Rescaled(keys, (1f, 1f), (0f, 2f)));
        IReadOnlyList<ParticleKey> back = ParticleCurves.Rescaled(taller, (4.2f, 10.2f), (0f, 1f));
        Assert.Equal(keys.Select(key => key.Value), back.Select(key => MathF.Round(key.Value, 4)));
        Assert.Equal(2f, back[0].OutSlope, 4);

        InspectorViewModel inspector = Inspecting(new() { ["start_size"] = """{"RandomBetweenCurves":{"min":{"keys":[]},"max":{"keys":[]}}}""" });
        List<(string Path, string After)> written = Written(inspector);
        Row<ParticleNumberRow>(inspector, "start_size").SetCurves([new ParticleKey(0f, 1f)], [new ParticleKey(0f, 3f)]);
        JsonNode both = JsonNode.Parse(Assert.Single(written).After)!["RandomBetweenCurves"]!;
        Assert.Equal((1f, 3f), (Assert.Single(ParticleNumberRow.KeysOf(both["min"])).Value, Assert.Single(ParticleNumberRow.KeysOf(both["max"])).Value));
    }

    /// <summary>
    /// A number that is infinite, or not a number, is never written, as no file can hold it: a curve
    /// with one in a key, a constant, a color's gradient; what is finite is.
    /// </summary>
    [Fact]
    public void WhatNoFileCanHoldIsNeverWritten()
    {
        InspectorViewModel inspector = Inspecting(new() { ["start_size"] = """{"Curve":{"keys":[]}}""" });
        List<(string Path, string After)> written = Written(inspector);
        ParticleNumberRow size = Row<ParticleNumberRow>(inspector, "start_size");
        size.SetCurve([new ParticleKey(0f, float.PositiveInfinity)]);
        size.SetCurve([new ParticleKey(0f, 1f) { OutSlope = float.NaN }]);
        size.SetConstant(float.NegativeInfinity);
        Assert.Empty(written);
        size.SetCurve([new ParticleKey(0f, 1f)]);
        Assert.Single(written);

        Assert.False(ParticleNumberRow.Finite(new JsonObject { ["a"] = new JsonArray(1.0, new JsonObject { ["b"] = double.NaN }) }));
        Assert.True(ParticleNumberRow.Finite(JsonNode.Parse("""{"a":[1.0,{"b":2.0}],"c":"word"}""")));
    }

    /// <summary>
    /// A key's handles shape the curve as the engine works them out: a handle's slope tilts it, its
    /// weight how long it keeps to it; Broken keys leave and reach at their own slopes; Linear goes
    /// straight; Constant holds to the next key.
    /// </summary>
    [Fact]
    public void HandlesShapeTheCurveAsTheEngineDoes()
    {
        static ParticleKey Free(float time, float value, float slope, float weight) =>
            new(time, value) { InSlope = slope, OutSlope = slope, InWeight = weight, OutWeight = weight, Mode = ParticleKeyMode.Free };

        ParticleKey[] light = [Free(0f, 0f, 0f, 0.1f), Free(1f, 1f, 0f, 0.1f)];
        ParticleKey[] heavy = [Free(0f, 0f, 0f, 0.9f), Free(1f, 1f, 0f, 0.9f)];
        Assert.True(ParticleCurves.At(heavy, 0.25f) < ParticleCurves.At(light, 0.25f));
        Assert.Equal(0.5f, ParticleCurves.At(heavy, 0.5f), 3);
        Assert.True(ParticleCurves.At([Free(0f, 0f, 4f, ParticleKey.Third), Free(1f, 1f, 0f, ParticleKey.Third)], 0.1f) > 0.25f);
        Assert.Equal(ParticleCurves.At([new ParticleKey(0f, 0f), new ParticleKey(1f, 1f)], 0.3f), ParticleCurves.At([Free(0f, 0f, 0f, ParticleKey.Third), Free(1f, 1f, 0f, ParticleKey.Third)], 0.3f), 5);

        ParticleKey[] peak = [new(0f, 0f), new(0.5f, 1f) { InSlope = 0f, OutSlope = -2f, Mode = ParticleKeyMode.Broken }, new(1f, 0f)];
        Assert.Equal((0f, -2f), (ParticleCurves.SlopeIn(peak, 1), ParticleCurves.SlopeOut(peak, 1)));

        ParticleKey[] straight = [new(0f, 0f) { Mode = ParticleKeyMode.Linear }, new(1f, 2f) { Mode = ParticleKeyMode.Linear }];
        Assert.Equal(0.5f, ParticleCurves.At(straight, 0.25f), 5);
        ParticleKey[] step = [new(0f, 3f) { Mode = ParticleKeyMode.Constant }, new(1f, 7f)];
        Assert.Equal((3f, 7f), (ParticleCurves.At(step, 0.99f), ParticleCurves.At(step, 1f)));
    }

    /// <summary>
    /// A curve is drawn as the engine works it out: through its keys, the first's before it and the
    /// last's after, rising all the way between rising keys and never over a peak; a gradient mixed in
    /// linear light.
    /// </summary>
    [Fact]
    public void CurvesAreDrawnAsTheEngineWorksThemOut()
    {
        ParticleKey[] rising = [new(0f, 0f), new(0.5f, 1f), new(1f, 4f)];
        Assert.Equal((0f, 0f, 1f, 4f, 4f), (ParticleCurves.At(rising, -1f), ParticleCurves.At(rising, 0f), ParticleCurves.At(rising, 0.5f), ParticleCurves.At(rising, 1f), ParticleCurves.At(rising, 2f)));
        float last = 0f;
        for (int step = 1; step <= 100; step++)
        {
            float now = ParticleCurves.At(rising, step / 100f);
            Assert.True(now >= last - 1e-5f, $"{last} then {now}");
            last = now;
        }

        ParticleKey[] hump = [new(0f, 0f), new(0.5f, 1f), new(1f, 0f)];
        Assert.All(Enumerable.Range(0, 101), step => Assert.True(ParticleCurves.At(hump, step / 100f) <= 1f + 1e-5f));
        Assert.Equal(0.5f, ParticleCurves.At(new ParticleKey[] { new(0f, 1f), new(1f, 0f) }, 0.5f), 4);
        Assert.Equal(0f, ParticleCurves.At(Array.Empty<ParticleKey>(), 0.5f));

        GradientKey[] fading = [new(0f, new Vector4(1f, 1f, 1f, 1f)), new(1f, new Vector4(0f, 0f, 0f, 0f))];
        Vector4 middle = ParticleCurves.At(fading, 0.5f);
        Assert.Equal(0.7354f, middle.X, 3);
        Assert.Equal(0.5f, middle.W, 4);
    }
}
