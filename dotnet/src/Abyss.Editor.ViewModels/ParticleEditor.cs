using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Particle Emitter, its settings in sections that work together: Main, Emission and
/// Shape; a module for each thing that changes over a particle's life, switched on by its heading;
/// and rendering.
/// </summary>
/// <remarks>
/// <para>
/// A particle number is one of four kinds (<see cref="ParticleNumberRow"/>): a constant, a random
/// value between two, a curve (over the emitter's cycle, or over a particle's life), or a random value
/// between two curves; a color is the same with gradients (<see cref="ParticleColorRow"/>). The
/// generic editor would show an enum's numbers and no curve, so these are drawn here.
/// </para>
/// <para>
/// A module is an optional field of the emitter (<c>Option</c> in the engine), so its heading's box
/// adds it, with its usual starting values, and removes it (<see cref="ParticleModuleRow"/>).
/// </para>
/// </remarks>
public sealed class ParticleEmitterEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "ParticleEmitter";

    /// <summary>Where the emitter keeps its texture among its choices, as a sprite keeps its image.</summary>
    public const string Texture = "texture";

    /// <summary>Where the emitter keeps its material among its choices, as a UI element keeps its.</summary>
    public const string Material = "material";

    /// <summary>Where the emitter keeps the mesh its particles are drawn as among its choices.</summary>
    public const string Mesh = "mesh";

    /// <summary>Where the emitter keeps the texture its trails are drawn with among its choices.</summary>
    public const string TrailTexture = "trail_texture";

    /// <summary>Where the emitter keeps the material its trails are drawn with among its choices.</summary>
    public const string TrailMaterial = "trail_material";

    /// <summary>
    /// What a trail's texture or material slot holds where it is the particles' own: Same as
    /// Particles, which no file is called, written as <see cref="SameValue"/>.
    /// </summary>
    public const string SameAsParticles = "<same>";

    /// <summary>What the engine keeps for Same as Particles among an emitter's choices.</summary>
    internal const string SameValue = """{"same":true}""";

    /// <summary>Whether a value the engine keeps says Same as Particles.</summary>
    internal static bool SaysSame(JsonObject named) => named["same"] is JsonValue same && same.TryGetValue(out bool yes) && yes;

    /// <summary>What a turn about an axis starts as where a box gives it one: none.</summary>
    private const string Still = """{"Constant":0.0}""";

    /// <inheritdoc/>
    public override string Title => "Particle Emitter";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows)
    {
        List<InspectorRow> built = [];
        bool ok = true;

        InspectorRow? Field(string field, string label) => rows.Numbers(Component, field, label);
        InspectorRow? Choice(string field, string label) => rows.Choice(Component, field, label);
        ChoicePart? Part(string field) => rows.ChoiceOf(Component, field) is { } choice ? new ChoicePart(choice, []) : null;
        InspectorRow? Number(string field, string label, string format) =>
            Part(field) is { } part ? new ParticleNumberRow(label, field, part, format) : null;
        InspectorRow? Color(string field, string label) =>
            Part(field) is { } part ? new ParticleColorRow(label, field, part) : null;

        void Group(string label, params InspectorRow?[] inside)
        {
            if (inside.Any(row => row is null))
            {
                ok = false;
                return;
            }

            built.Add(new GroupRow(label, open: true, inside.Length));
            built.AddRange(inside!);
        }

        void Module(string label, string field, string starting, Func<ChoicePart, InspectorRow[]> inside)
        {
            if (rows.ChoiceOf(Component, field) is not { } choice)
            {
                ok = false;
                return;
            }

            InspectorRow[] made = inside(new ChoicePart(choice, []));
            built.Add(new ParticleModuleRow(label, choice, made.Length, starting));
            built.AddRange(made);
        }

        ChoiceViewModel? mode = rows.ChoiceOf(Component, "render_mode");
        bool Meshed() => mode?.Value == "\"Mesh\"";
        FieldViewModel? flat = rows.FieldOf(Component, "flat").Field;
        bool Flat() => flat is { Values: [{ } value, ..] } && value.Value != 0;
        static bool On(ChoiceViewModel choice) => choice.Value is { Length: > 0 } value && value != "null";
        InspectorRow Shown(InspectorRow row, Func<bool> shown) => new ShownWhileRow(row, shown);

        // A sub-emitter plays as its parent fires it, never as play starts, nor warmed.
        ChoiceViewModel? fired = rows.ChoiceOf(Component, "sub_emitter");
        bool Fired() => fired is not null && On(fired);
        ChoiceViewModel? trailed = rows.ChoiceOf(Component, "trails");
        bool Trailed() => trailed is not null && On(trailed);

        // A number given its axes apart by a box above it: the number along X - about Z, a square's
        // face, for a turn - and the others' rows in its place while the box is ticked. Depth along
        // Z, and a turn about X and Y, only a mesh has, so their rows and a turn's box are shown
        // only while the emitter draws one.
        InspectorRow[] Apart(string box, ChoicePart number, ChoiceViewModel? axes, string code, string plain, string prefix, string format, bool turn)
        {
            if (axes is null)
            {
                ok = false;
                return [];
            }

            var part = new ChoicePart(axes, []);
            bool Ticked() => On(axes) && (!turn || Meshed());
            string Named(string axis) => prefix.Length == 0 ? axis : $"{prefix} {axis}";
            var ticked = new ParticleAxesRow(box, axes, number, turn ? Still : null, turn ? ["x", "y"] : ["y", "z"]);
            InspectorRow[] around = turn
                ?
                [
                    Shown(new ParticleNumberRow(Named("X"), $"{axes.Path}.x", part.Within("x"), format), Ticked),
                    Shown(new ParticleNumberRow(Named("Y"), $"{axes.Path}.y", part.Within("y"), format), Ticked),
                    Shown(new ParticleNumberRow(Named("Z"), $"{code}.z", number, format), Ticked),
                ]
                :
                [
                    Shown(new ParticleNumberRow(Named("X"), $"{code}.x", number, format), Ticked),
                    Shown(new ParticleNumberRow(Named("Y"), $"{axes.Path}.y", part.Within("y"), format), Ticked),
                    Shown(new ParticleNumberRow(Named("Z"), $"{axes.Path}.z", part.Within("z"), format), () => Ticked() && Meshed()),
                ];
            return
            [
                turn ? Shown(ticked, Meshed) : ticked,
                Shown(new ParticleNumberRow(plain, code, number, format), () => !Ticked()),
                .. around,
            ];
        }

        InspectorRow[] OverLife(ChoicePart part, string field, string label, string format, bool turn) =>
            Apart("Separate Axes", part, rows.ChoiceOf(Component, $"{field}_3d"), field, label, string.Empty, format, turn);

        InspectorRow?[] Started(string field, string label, string format, bool turn) =>
            Part(field) is { } number
                ? Apart($"3D {label}", number, rows.ChoiceOf(Component, $"{field}_3d"), field, label, label, format, turn)
                : new InspectorRow?[] { null };

        Func<ChoicePart, InspectorRow[]> Axes(string field) => part =>
        [
            new ParticleNumberRow("X", $"{field}.x", part.Within("x"), "%.2f"),
            new ParticleNumberRow("Y", $"{field}.y", part.Within("y"), "%.2f"),
            new ParticleNumberRow("Z", $"{field}.z", part.Within("z"), "%.2f"),
            new PartChoiceRow("Space", $"{field}.space", part.Within("space"), ["Local", "World"]),
        ];

        Group(
            "Main",
            [
                Field("duration", "Duration"),
                Field("looping", "Looping"),
                While(Field("prewarm", "Prewarm"), () => !Fired()),
                Number("start_delay", "Start Delay", "%.2f s"),
                Number("start_lifetime", "Start Lifetime", "%.2f s"),
                Number("start_speed", "Start Speed", "%.2f"),
                .. Started("start_size", "Start Size", "%.2f", turn: false),
                .. Started("start_rotation", "Start Rotation", "%.1f°", turn: true),
                Color("start_color", "Start Color"),
                Number("gravity", "Gravity Modifier", "%.2f"),
                Choice("simulation_space", "Simulation Space"),
                Field("simulation_speed", "Simulation Speed"),
                Field("max_particles", "Max Particles"),
                While(Field("play_on_awake", "Play On Awake"), () => !Fired()),
            ]);
        Group(
            "Emission",
            Number("rate_over_time", "Rate over Time", "%.1f"),
            Number("rate_over_distance", "Rate over Distance", "%.1f"),
            rows.ChoiceOf(Component, "bursts") is { } bursts ? new ParticleBurstsRow("Bursts", bursts) : null);
        Group("Shape", Choice("shape", "Shape"), Field("randomize_direction", "Randomize Direction"));
        Module("Velocity over Lifetime", "velocity_over_lifetime", ParticleModuleRow.StartingAxes, Axes("velocity_over_lifetime"));
        Module("Force over Lifetime", "force_over_lifetime", ParticleModuleRow.StartingAxes, Axes("force_over_lifetime"));
        Module("Color over Lifetime", "color_over_lifetime", ParticleModuleRow.StartingFade, part => [new ParticleColorRow("Color", "color_over_lifetime", part)]);
        Module("Size over Lifetime", "size_over_lifetime", ParticleModuleRow.StartingShrink, part => OverLife(part, "size_over_lifetime", "Size", "%.2f", turn: false));
        Module("Rotation over Lifetime", "rotation_over_lifetime", ParticleModuleRow.StartingTurn, part => OverLife(part, "rotation_over_lifetime", "Angular Velocity", "%.1f°/s", turn: true));
        Module(
            "Noise",
            "noise",
            ParticleModuleRow.StartingNoise,
            part =>
            [
                new PartNumberRow("Strength", "noise.strength", part.Within("strength"), "%.2f"),
                new PartNumberRow("Frequency", "noise.frequency", part.Within("frequency"), "%.2f"),
                new PartNumberRow("Scroll Speed", "noise.scroll_speed", part.Within("scroll_speed"), "%.2f"),
            ]);
        Module(
            "Collision",
            "collision",
            ParticleModuleRow.StartingCollision,
            part =>
            {
                // In World mode, the physics package it meets and the layers of what it meets there.
                var meets = new PartChoiceRow("Mode", "collision.mode", part.Within("mode"), ["Planes", "World"]);
                bool World() => meets.Variant == "World";
                if (Field("collides_with", "Collides With") is not { } layers)
                {
                    ok = false;
                    return [];
                }

                return
                [
                    meets,
                    new ShownWhileRow(new ParticleColliderRow("Collide With", "collision.collide_with", part.Within("collide_with"), Flat), World),
                    new ShownWhileRow(layers, World),
                    .. Responses(part),
                ];
            });

        Module(
            "External Forces",
            "external_forces",
            ParticleModuleRow.StartingExternalForces,
            part =>
            {
                // The Particle Force Fields on the layers it counts move its particles, this much.
                if (Field("influenced_by", "Influenced By") is not { } layers)
                {
                    ok = false;
                    return [];
                }

                return [new PartNumberRow("Multiplier", "external_forces.multiplier", part.Within("multiplier"), "%.2f"), layers];
            });

        Group("Sub Emitters", new SubEmittersRow(rows.Inspector, Flat));
        Module(
            "Sub Emitter",
            "sub_emitter",
            ParticleModuleRow.StartingSubEmitter,
            part =>
            [
                new PartChoiceRow("Trigger", "sub_emitter.trigger", part.Within("trigger"), ["Birth", "Collision", "Death"]),
                new PartNumberRow("Emit Probability", "sub_emitter.probability", part.Within("probability"), "%.2f") { Least = 0 },
                new PartTicksRow(
                    "Inherit",
                    "sub_emitter.inherit",
                    [
                        ("Color", part.Within("inherit_color")),
                        ("Size", part.Within("inherit_size")),
                        ("Rotation", part.Within("inherit_rotation")),
                        ("Lifetime", part.Within("inherit_lifetime")),
                    ]),
                new PartNumberRow("Inherit Velocity", "sub_emitter.inherit_velocity", part.Within("inherit_velocity"), "%.2f"),
            ]);

        Module(
            "Trails",
            "trails",
            ParticleModuleRow.StartingTrails,
            part =>
            {
                // Each particle's trail has what Particle mode says of it; Ribbon mode, how many.
                var mode = new PartChoiceRow("Mode", "trails.mode", part.Within("mode"), ["Particle", "Ribbon"]);
                bool Behind() => mode.Variant == "Particle";
                var lying = new PartChoiceRow("Texture Mode", "trails.texture_mode", part.Within("texture_mode"), ["Stretch", "Tile"]);
                return
                [
                    mode,
                    new ShownWhileRow(new PartNumberRow("Ratio", "trails.ratio", part.Within("ratio"), "%.2f") { Least = 0 }, Behind),
                    new ShownWhileRow(new ParticleNumberRow("Lifetime", "trails.lifetime", part.Within("lifetime"), "%.2f"), Behind),
                    new ShownWhileRow(new PartNumberRow("Minimum Vertex Distance", "trails.minimum_vertex_distance", part.Within("minimum_vertex_distance"), "%.2f") { Least = 0 }, Behind),
                    new ShownWhileRow(new PartTicksRow("Die with Particles", "trails.die_with_particles", [(string.Empty, part.Within("die_with_particles"))]), Behind),
                    new ShownWhileRow(new PartNumberRow("Ribbon Count", "trails.ribbon_count", part.Within("ribbon_count"), "%d") { Whole = true, Least = 1 }, () => !Behind()),
                    lying,
                    new ShownWhileRow(new PartNumberRow("Tile Length", "trails.tile_length", part.Within("tile_length"), "%.2f") { Least = 0.01f }, () => lying.Variant == "Tile"),
                    new PartTicksRow("Size Affects", "trails.size_affects", [("Width", part.Within("size_affects_width")), ("Lifetime", part.Within("size_affects_lifetime"))]),
                    new PartTicksRow("Inherit Particle Color", "trails.inherit_particle_color", [(string.Empty, part.Within("inherit_particle_color"))]),
                    new ParticleColorRow("Color over Lifetime", "trails.color_over_lifetime", part.Within("color_over_lifetime")),
                    new ParticleNumberRow("Width over Trail", "trails.width_over_trail", part.Within("width_over_trail"), "%.2f"),
                    new ParticleColorRow("Color over Trail", "trails.color_over_trail", part.Within("color_over_trail")),
                ];
            });

        InspectorRow[] Responses(ChoicePart part) =>
            [
                new ParticleNumberRow("Dampen", "collision.dampen", part.Within("dampen"), "%.2f"),
                new ParticleNumberRow("Bounce", "collision.bounce", part.Within("bounce"), "%.2f"),
                new ParticleNumberRow("Lifetime Loss", "collision.lifetime_loss", part.Within("lifetime_loss"), "%.2f"),
                new PartNumberRow("Min Kill Speed", "collision.min_kill_speed", part.Within("min_kill_speed"), "%.2f") { Least = 0 },
                new PartNumberRow("Max Kill Speed", "collision.max_kill_speed", part.Within("max_kill_speed"), "%.2f") { Least = 0 },
                new PartNumberRow("Radius Scale", "collision.radius_scale", part.Within("radius_scale"), "%.2f") { Least = 0 },
            ];
        Module(
            "Texture Sheet Animation",
            "texture_sheet",
            ParticleModuleRow.StartingSheet,
            part =>
            {
                var animation = new PartChoiceRow("Animation", "texture_sheet.animation", part.Within("animation"), ["WholeSheet", "SingleRow", "RandomRow"]);
                var time = new PartChoiceRow("Time Mode", "texture_sheet.time_mode", part.Within("time_mode"), ["Lifetime", "Fps"])
                {
                    Names = new Dictionary<string, string>(StringComparer.Ordinal) { ["Fps"] = "FPS" },
                };
                bool Lifetime() => time.Variant == "Lifetime";
                return
                [
                    new PartNumberRow("Tiles X", "texture_sheet.tiles_x", part.Within("tiles_x"), "%d") { Whole = true, Least = 1 },
                    new PartNumberRow("Tiles Y", "texture_sheet.tiles_y", part.Within("tiles_y"), "%d") { Whole = true, Least = 1 },
                    animation,
                    new ShownWhileRow(new PartNumberRow("Row", "texture_sheet.row", part.Within("row"), "%d") { Whole = true, Least = 0 }, () => animation.Variant == "SingleRow"),
                    time,
                    new ShownWhileRow(new ParticleNumberRow("Frame over Time", "texture_sheet.frame_over_time", part.Within("frame_over_time"), "%.2f"), Lifetime),
                    new ShownWhileRow(new PartNumberRow("Frames per Second", "texture_sheet.fps", part.Within("fps"), "%.1f") { Least = 0 }, () => !Lifetime()),
                    new ParticleNumberRow("Start Frame", "texture_sheet.start_frame", part.Within("start_frame"), "%.0f"),
                    new ShownWhileRow(new PartNumberRow("Cycles", "texture_sheet.cycles", part.Within("cycles"), "%.2f") { Least = 0 }, Lifetime),
                ];
            });

        ChoiceViewModel? material = rows.ChoiceOf(Component, Material);
        bool Stretched() => mode?.Value == "\"Stretched\"";

        // A material file says how they look in 3D; flat, or with none, the texture and blending do.
        bool Textured() => Flat() || material is null || ParticleMaterialRow.KeyOf(material.Value).Length == 0;

        // So too for the trails: their own material, the particles', or their own texture.
        ChoiceViewModel? trailMaterial = rows.ChoiceOf(Component, TrailMaterial);
        bool TrailTextured()
        {
            string key = trailMaterial is null ? string.Empty : ParticleMaterialRow.KeyOf(trailMaterial.Value);
            return Trailed() && (Flat() || key.Length == 0 || (key == SameAsParticles && Textured()));
        }

        InspectorRow? While(InspectorRow? row, Func<bool> shown) => row is null ? null : new ShownWhileRow(row, shown);
        Group(
            "Renderer",
            Choice("render_mode", "Render Mode"),
            While(rows.ChoiceOf(Component, Mesh) is { } mesh ? new ParticleMeshRow(mesh) : null, Meshed),
            While(Field("speed_scale", "Speed Scale"), Stretched),
            While(Field("length_scale", "Length Scale"), Stretched),
            While(material is null ? null : new ParticleMaterialRow(material), () => !Flat()),
            While(
                rows.ChoiceOf(Component, Texture) is { } texture
                    ? new SpriteImageRow(texture, "Texture", "Soft Dot", "The picture each particle is drawn with: drop an image here, or pick one of the engine's shapes or the project's images with the button. A soft white dot until it is given one")
                    : null,
                Textured),
            While(Choice("blending", "Blending"), Textured),
            While(
                rows.ChoiceOf(Component, TrailTexture) is { } trailTexture
                    ? new SpriteImageRow(trailTexture, "Trail Texture", "Soft Streak", "The picture its trails are drawn with: drop an image here, or pick one of the engine's shapes, the project's images or the particles' own with the button. A soft streak until it is given one", offersSame: true)
                    : null,
                TrailTextured),
            While(trailMaterial is null ? null : new ParticleMaterialRow(trailMaterial, "Trail Material", offersSame: true), () => Trailed() && !Flat()),
            Field("flat", "Flat"),
            While(Field("sorting_layer", "Sorting Layer"), Flat),
            While(Field("order_in_layer", "Order in Layer"), Flat));

        return ok ? built : null;
    }
}

/// <summary>How a curve's key's slopes are worked out, as the engine's <c>ParticleKeyMode</c> says.</summary>
public enum ParticleKeyMode
{
    /// <summary>Smooth, and never past the keys either side.</summary>
    Auto,

    /// <summary>As its handles say, the two the same slope.</summary>
    Free,

    /// <summary>As its handles say, each its own.</summary>
    Broken,

    /// <summary>Straight to the keys either side.</summary>
    Linear,

    /// <summary>Its value held to the next key.</summary>
    Constant,
}

/// <summary>
/// A key of a particle curve: how far along, from 0 to 1, what it is there, and how the curve leaves
/// and reaches it - its slopes and how far its handles reach, as shares of the way to the keys either
/// side, and the mode that says which of those it keeps.
/// </summary>
/// <param name="Time">How far along.</param>
/// <param name="Value">What it is there.</param>
public readonly record struct ParticleKey(float Time, float Value)
{
    /// <summary>The weight a handle has unless it says another: a third, which makes the curve a plain cubic.</summary>
    public const float Third = 1f / 3f;

    /// <summary>How steeply the curve reaches it: Free and Broken.</summary>
    public float InSlope { get; init; }

    /// <summary>How steeply the curve leaves it: Free and Broken.</summary>
    public float OutSlope { get; init; }

    /// <summary>How far back its handle in reaches, as a share of the way to the key before: Free and Broken.</summary>
    public float InWeight { get; init; } = Third;

    /// <summary>How far on its handle out reaches, as a share of the way to the key after: Free and Broken.</summary>
    public float OutWeight { get; init; } = Third;

    /// <summary>How its slopes are worked out.</summary>
    public ParticleKeyMode Mode { get; init; }
}

/// <summary>A key of a gradient: how far along, from 0 to 1, and its color there, sRGB and alpha.</summary>
/// <param name="Time">How far along.</param>
/// <param name="Color">Its color: red, green, blue in sRGB, and alpha.</param>
public readonly record struct GradientKey(float Time, Vector4 Color);

/// <summary>
/// A number a particle is given, as one of its four kinds: Constant, Random Between Two Constants,
/// Curve, or Random Between Two Curves. See <see cref="ParticleEmitterEditor"/>.
/// </summary>
public sealed class ParticleNumberRow : InspectorRow
{
    internal ParticleNumberRow(string label, string code, ChoicePart part, string format)
        : base(label, code)
    {
        Part = part;
        Format = format;
    }

    /// <summary>The kinds a number is, by the engine's names and what the row calls each.</summary>
    public static IReadOnlyList<(string Mode, string Label)> Modes { get; } =
    [
        ("Constant", "Constant"),
        ("RandomBetween", "Random Between Two Constants"),
        ("Curve", "Curve"),
        ("RandomBetweenCurves", "Random Between Two Curves"),
    ];

    /// <summary>Where it is in the emitter's value.</summary>
    public ChoicePart Part { get; }

    /// <summary>How its numbers are written: <c>%.2f s</c>.</summary>
    public string Format { get; }

    /// <summary>Whether the emitter holds it: not while its module is off.</summary>
    public bool There => Kind(Part.Read()) is not null;

    /// <summary>Which kind it is: one of <see cref="Modes"/>.</summary>
    public string Mode => Kind(Part.Read()) ?? "Constant";

    /// <summary>Its number, Constant.</summary>
    public float Constant => Number(Body(Part.Read()));

    /// <summary>The least and the most it is, Random Between Two Constants.</summary>
    public (float Min, float Max) Range => Body(Part.Read()) is JsonObject range ? (Number(range["min"]), Number(range["max"])) : (0f, 0f);

    /// <summary>Its curve; for Random Between Two Curves, the one it is at least.</summary>
    public IReadOnlyList<ParticleKey> Curve => Mode == "RandomBetweenCurves" ? KeysOf(Body(Part.Read())?["min"]) : KeysOf(Body(Part.Read()));

    /// <summary>The curve it is at most, Random Between Two Curves; none otherwise.</summary>
    public IReadOnlyList<ParticleKey> MaxCurve => Mode == "RandomBetweenCurves" ? KeysOf(Body(Part.Read())?["max"]) : [];

    /// <summary>Whether those picked hold other numbers: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether a value is being dragged: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Part.Choice.Editing;
        set => Part.Choice.Editing = value;
    }

    /// <summary>
    /// Makes it another kind, from what it is: a constant two of it or a flat curve; two numbers a
    /// curve rising from the least to the most, or a constant of the most; a curve two of it, or a
    /// constant of where it starts.
    /// </summary>
    public void SetMode(string mode) => Set(Convert(Part.Read(), mode), $"{Label} to {Modes.FirstOrDefault(each => each.Mode == mode).Label}");

    /// <summary>Gives it <paramref name="value"/>, Constant.</summary>
    public void SetConstant(float value) => Set(Wrap("Constant", JsonValue.Create(value)), Label);

    /// <summary>Gives it the range from <paramref name="min"/> to <paramref name="max"/>, Random Between Two Constants.</summary>
    public void SetRange(float min, float max) =>
        Set(Wrap("RandomBetween", new JsonObject { ["min"] = min, ["max"] = max }), Label);

    /// <summary>Gives it the curve <paramref name="keys"/>: the one, or for Random Between Two Curves, the one at most where <paramref name="most"/>.</summary>
    public void SetCurve(IReadOnlyList<ParticleKey> keys, bool most = false)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (Mode == "RandomBetweenCurves")
        {
            JsonNode? body = Body(Part.Read());
            JsonObject curves = new()
            {
                ["min"] = most ? body?["min"]?.DeepClone() : CurveOf(keys),
                ["max"] = most ? CurveOf(keys) : body?["max"]?.DeepClone(),
            };
            Set(Wrap("RandomBetweenCurves", curves), Label);
            return;
        }

        Set(Wrap("Curve", CurveOf(keys)), Label);
    }

    /// <summary>
    /// Gives it both its curves at once, as one change: <paramref name="least"/>, and for Random Between
    /// Two Curves <paramref name="most"/>; what a grid made taller or shorter does to both.
    /// </summary>
    public void SetCurves(IReadOnlyList<ParticleKey> least, IReadOnlyList<ParticleKey> most)
    {
        ArgumentNullException.ThrowIfNull(least);
        ArgumentNullException.ThrowIfNull(most);
        if (Mode == "RandomBetweenCurves")
        {
            Set(Wrap("RandomBetweenCurves", new JsonObject { ["min"] = CurveOf(least), ["max"] = CurveOf(most) }), Label);
            return;
        }

        Set(Wrap("Curve", CurveOf(least)), Label);
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        string mine = Part.Read()?.ToJsonString() ?? string.Empty;
        bool mixed = peers.OfType<ParticleNumberRow>().Any(peer => (peer.Part.Read()?.ToJsonString() ?? string.Empty) != mine);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The kind <paramref name="value"/> is, or null for none of them.</summary>
    internal static string? Kind(JsonNode? value) =>
        value is JsonObject { Count: 1 } one && Modes.Any(each => each.Mode == one.First().Key) ? one.First().Key : null;

    /// <summary>What <paramref name="value"/> is made as another kind.</summary>
    internal static JsonNode Convert(JsonNode? value, string mode)
    {
        string from = Kind(value) ?? "Constant";
        JsonNode? body = Body(value);
        (float low, float high) = from switch
        {
            "Constant" => (Number(body), Number(body)),
            "RandomBetween" => (Number(body?["min"]), Number(body?["max"])),
            "Curve" => Extent(KeysOf(body)),
            _ => (Extent(KeysOf(body?["min"])).Low, Extent(KeysOf(body?["max"])).High),
        };

        IReadOnlyList<ParticleKey> curve = from switch
        {
            "Curve" => KeysOf(body),
            "RandomBetweenCurves" => KeysOf(body?["max"]),
            "RandomBetween" => [new ParticleKey(0f, low), new ParticleKey(1f, high)],
            _ => [new ParticleKey(0f, low), new ParticleKey(1f, low)],
        };

        return mode switch
        {
            "RandomBetween" => Wrap(mode, new JsonObject { ["min"] = low, ["max"] = high }),
            "Curve" => Wrap(mode, CurveOf(curve)),
            "RandomBetweenCurves" => Wrap(mode, new JsonObject
            {
                ["min"] = CurveOf(from == "RandomBetweenCurves" ? KeysOf(body?["min"]) : curve),
                ["max"] = CurveOf(curve),
            }),
            _ => Wrap("Constant", JsonValue.Create(from == "RandomBetween" ? high : curve.Count > 0 ? curve[0].Value : low)),
        };
    }

    /// <summary>The keys a curve's value holds, in order of their times.</summary>
    internal static IReadOnlyList<ParticleKey> KeysOf(JsonNode? curve) =>
        curve?["keys"] is JsonArray keys
            ? [.. keys.OfType<JsonObject>().Select(KeyOf).OrderBy(key => key.Time)]
            : [];

    /// <summary>A key a curve's value holds, what it leaves out as a key starts.</summary>
    private static ParticleKey KeyOf(JsonObject key) => new(Number(key["time"]), Number(key["value"]))
    {
        InSlope = Number(key["in_slope"]),
        OutSlope = Number(key["out_slope"]),
        InWeight = key["in_weight"] is null ? ParticleKey.Third : Number(key["in_weight"]),
        OutWeight = key["out_weight"] is null ? ParticleKey.Third : Number(key["out_weight"]),
        Mode = key["mode"] is JsonValue mode && mode.TryGetValue(out string? named) && Enum.TryParse(named, out ParticleKeyMode parsed) ? parsed : ParticleKeyMode.Auto,
    };

    /// <summary>A curve's value holding <paramref name="keys"/>, in order of their times.</summary>
    internal static JsonObject CurveOf(IReadOnlyList<ParticleKey> keys) => new()
    {
        ["keys"] = new JsonArray([.. keys.OrderBy(key => key.Time).Select(key => (JsonNode)new JsonObject
        {
            ["time"] = key.Time,
            ["value"] = key.Value,
            ["in_slope"] = key.InSlope,
            ["out_slope"] = key.OutSlope,
            ["in_weight"] = key.InWeight,
            ["out_weight"] = key.OutWeight,
            ["mode"] = key.Mode.ToString(),
        })]),
    };

    /// <summary>A number a JSON value holds, or nought.</summary>
    /// <remarks>Whether it was read from text or made here: a value made of a <c>float</c> gives no <c>double</c>, so it is read as it would be written.</remarks>
    internal static float Number(JsonNode? value) =>
        value is JsonValue number && number.GetValueKind() == JsonValueKind.Number
            ? float.Parse(number.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
            : 0f;

    /// <summary>What a variant's value holds: its body under its name.</summary>
    internal static JsonNode? Body(JsonNode? value) => value is JsonObject { Count: 1 } one ? one.First().Value : null;

    /// <summary>A variant's value: <paramref name="body"/> under <paramref name="variant"/>.</summary>
    internal static JsonObject Wrap(string variant, JsonNode? body) => new() { [variant] = body };

    /// <summary>The lowest and highest of a curve's keys.</summary>
    private static (float Low, float High) Extent(IReadOnlyList<ParticleKey> keys) =>
        keys.Count == 0 ? (0f, 0f) : (keys.Min(key => key.Value), keys.Max(key => key.Value));

    /// <summary>Writes <paramref name="value"/> to every emitter picked; nothing, where a number in it is infinite or not a number, which no file can hold.</summary>
    private void Set(JsonNode value, string what)
    {
        if (!Finite(value))
        {
            return;
        }

        string text = value.ToJsonString();
        Across<ParticleNumberRow>(row => row.Part.WriteOn(row.Part.Choice, JsonNode.Parse(text), what));
    }

    /// <summary>Whether every number in <paramref name="node"/> is one a file can hold: none infinite, none not a number.</summary>
    internal static bool Finite(JsonNode? node) => node switch
    {
        JsonObject fields => fields.All(field => Finite(field.Value)),
        JsonArray items => items.All(Finite),
        JsonValue single when single.TryGetValue(out float number) => float.IsFinite(number),
        JsonValue single when single.TryGetValue(out double number) => double.IsFinite(number),
        _ => true,
    };
}

/// <summary>
/// A color a particle is given, as one of its four kinds: Constant, Random Between Two Colors,
/// Gradient, or Random Between Two Gradients. See <see cref="ParticleEmitterEditor"/>.
/// </summary>
public sealed class ParticleColorRow : InspectorRow
{
    /// <summary>The colors its swatches edit, by which swatch, kept while a picker is open on one.</summary>
    private readonly Dictionary<string, ColorViewModel> _swatches = [];

    internal ParticleColorRow(string label, string code, ChoicePart part)
        : base(label, code) => Part = part;

    /// <summary>
    /// The color a swatch of it edits, as every color in the Inspector is edited, its picker and all:
    /// <c>constant</c>, one of two, <c>a</c> or <c>b</c>, or a gradient's key, <c>key0:2</c> - the
    /// first gradient's third - or <c>key1:2</c>, the second's.
    /// </summary>
    public ColorViewModel Swatch(string slot)
    {
        ArgumentException.ThrowIfNullOrEmpty(slot);
        LinearColor now = Linear(ColorIn(slot));
        if (_swatches.TryGetValue(slot, out ColorViewModel? held))
        {
            held.Update(now);
            return held;
        }

        var made = new ColorViewModel(slot, now, color => SetSlot(slot, Srgb(color)), alpha: true, held: holding => Editing = holding);
        _swatches[slot] = made;
        return made;
    }

    /// <summary>The color in a swatch's slot now, sRGB and alpha; white for a key not there.</summary>
    private Vector4 ColorIn(string slot) => slot switch
    {
        "constant" => Constant,
        "a" => Pair.A,
        "b" => Pair.B,
        _ when KeyOf(slot) is var (second, index) && (second ? OtherGradient : Gradient) is var keys && index < keys.Count => keys[index].Color,
        _ => Vector4.One,
    };

    /// <summary>Gives a swatch's slot <paramref name="color"/>.</summary>
    private void SetSlot(string slot, Vector4 color)
    {
        switch (slot)
        {
            case "constant":
                SetConstant(color);
                break;
            case "a":
                SetPair(color, Pair.B);
                break;
            case "b":
                SetPair(Pair.A, color);
                break;
            default:
                if (KeyOf(slot) is var (second, index) && (second ? OtherGradient : Gradient) is var keys && index < keys.Count)
                {
                    SetGradient([.. keys.Select((key, at) => at == index ? key with { Color = color } : key)], second);
                }

                break;
        }
    }

    /// <summary>Which gradient and key a slot names: <c>key1:2</c> the second's third.</summary>
    private static (bool Second, int Index)? KeyOf(string slot) =>
        slot.StartsWith("key", StringComparison.Ordinal) && slot.Length > 4 && slot[4] == ':'
        && int.TryParse(slot.AsSpan(5), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index)
            ? (slot[3] == '1', index)
            : null;

    private static LinearColor Linear(Vector4 srgb) =>
        new(ColorSpace.ToLinear(srgb.X), ColorSpace.ToLinear(srgb.Y), ColorSpace.ToLinear(srgb.Z), srgb.W);

    private static Vector4 Srgb(LinearColor color) =>
        new((float)ColorSpace.ToSrgb(Math.Clamp(color.R, 0d, 1d)), (float)ColorSpace.ToSrgb(Math.Clamp(color.G, 0d, 1d)), (float)ColorSpace.ToSrgb(Math.Clamp(color.B, 0d, 1d)), (float)color.A);

    /// <summary>The kinds a color is, by the engine's names and what the row calls each.</summary>
    public static IReadOnlyList<(string Mode, string Label)> Modes { get; } =
    [
        ("Constant", "Color"),
        ("RandomBetween", "Random Between Two Colors"),
        ("Gradient", "Gradient"),
        ("RandomBetweenGradients", "Random Between Two Gradients"),
    ];

    /// <summary>Where it is in the emitter's value.</summary>
    public ChoicePart Part { get; }

    /// <summary>Whether the emitter holds it: not while its module is off.</summary>
    public bool There => Kind(Part.Read()) is not null;

    /// <summary>Which kind it is: one of <see cref="Modes"/>.</summary>
    public string Mode => Kind(Part.Read()) ?? "Constant";

    /// <summary>Its color, Constant: sRGB and alpha.</summary>
    public Vector4 Constant => ColorOf(ParticleNumberRow.Body(Part.Read()));

    /// <summary>Its two colors, Random Between Two Colors.</summary>
    public (Vector4 A, Vector4 B) Pair =>
        ParticleNumberRow.Body(Part.Read()) is JsonObject pair ? (ColorOf(pair["a"]), ColorOf(pair["b"])) : (Vector4.One, Vector4.One);

    /// <summary>Its gradient; for Random Between Two Gradients, the first.</summary>
    public IReadOnlyList<GradientKey> Gradient =>
        Mode == "RandomBetweenGradients" ? KeysOf(ParticleNumberRow.Body(Part.Read())?["a"]) : KeysOf(ParticleNumberRow.Body(Part.Read()));

    /// <summary>The second gradient, Random Between Two Gradients; none otherwise.</summary>
    public IReadOnlyList<GradientKey> OtherGradient =>
        Mode == "RandomBetweenGradients" ? KeysOf(ParticleNumberRow.Body(Part.Read())?["b"]) : [];

    /// <summary>Whether those picked hold other colors: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether a color or a key is being changed: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Part.Choice.Editing;
        set => Part.Choice.Editing = value;
    }

    /// <summary>Makes it another kind, from what it is: a color a gradient of it, two colors one from the first to the second.</summary>
    public void SetMode(string mode)
    {
        JsonNode? value = Part.Read();
        string from = Kind(value) ?? "Constant";
        JsonNode? body = ParticleNumberRow.Body(value);
        (Vector4 first, Vector4 last) = from switch
        {
            "Constant" => (ColorOf(body), ColorOf(body)),
            "RandomBetween" => (ColorOf(body?["a"]), ColorOf(body?["b"])),
            "Gradient" => Ends(KeysOf(body)),
            _ => Ends(KeysOf(body?["a"])),
        };
        IReadOnlyList<GradientKey> gradient = from switch
        {
            "Gradient" => KeysOf(body),
            "RandomBetweenGradients" => KeysOf(body?["a"]),
            _ => [new GradientKey(0f, first), new GradientKey(1f, last)],
        };

        JsonNode made = mode switch
        {
            "RandomBetween" => ParticleNumberRow.Wrap(mode, new JsonObject { ["a"] = Written(first), ["b"] = Written(last) }),
            "Gradient" => ParticleNumberRow.Wrap(mode, GradientOf(gradient)),
            "RandomBetweenGradients" => ParticleNumberRow.Wrap(mode, new JsonObject
            {
                ["a"] = GradientOf(gradient),
                ["b"] = GradientOf(from == "RandomBetweenGradients" ? KeysOf(body?["b"]) : gradient),
            }),
            _ => ParticleNumberRow.Wrap("Constant", Written(first)),
        };
        Set(made, $"{Label} to {Modes.FirstOrDefault(each => each.Mode == mode).Label}");
    }

    /// <summary>Gives it <paramref name="color"/>, Constant.</summary>
    public void SetConstant(Vector4 color) => Set(ParticleNumberRow.Wrap("Constant", Written(color)), Label);

    /// <summary>Gives it the two colors, Random Between Two Colors.</summary>
    public void SetPair(Vector4 a, Vector4 b) =>
        Set(ParticleNumberRow.Wrap("RandomBetween", new JsonObject { ["a"] = Written(a), ["b"] = Written(b) }), Label);

    /// <summary>Gives it the gradient <paramref name="keys"/>: the one, or for Random Between Two Gradients, the second where <paramref name="second"/>.</summary>
    public void SetGradient(IReadOnlyList<GradientKey> keys, bool second = false)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (Mode == "RandomBetweenGradients")
        {
            JsonNode? body = ParticleNumberRow.Body(Part.Read());
            Set(ParticleNumberRow.Wrap("RandomBetweenGradients", new JsonObject
            {
                ["a"] = second ? body?["a"]?.DeepClone() : GradientOf(keys),
                ["b"] = second ? GradientOf(keys) : body?["b"]?.DeepClone(),
            }), Label);
            return;
        }

        Set(ParticleNumberRow.Wrap("Gradient", GradientOf(keys)), Label);
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        string mine = Part.Read()?.ToJsonString() ?? string.Empty;
        bool mixed = peers.OfType<ParticleColorRow>().Any(peer => (peer.Part.Read()?.ToJsonString() ?? string.Empty) != mine);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The kind <paramref name="value"/> is, or null for none of them.</summary>
    internal static string? Kind(JsonNode? value) =>
        value is JsonObject { Count: 1 } one && Modes.Any(each => each.Mode == one.First().Key) ? one.First().Key : null;

    /// <summary>The keys a gradient's value holds, in order of their times.</summary>
    internal static IReadOnlyList<GradientKey> KeysOf(JsonNode? gradient) =>
        gradient?["keys"] is JsonArray keys
            ? [.. keys.OfType<JsonObject>().Select(key => new GradientKey(ParticleNumberRow.Number(key["time"]), ColorOf(key["color"]))).OrderBy(key => key.Time)]
            : [];

    /// <summary>A gradient's value holding <paramref name="keys"/>, in order of their times.</summary>
    internal static JsonObject GradientOf(IReadOnlyList<GradientKey> keys) => new()
    {
        ["keys"] = new JsonArray([.. keys.OrderBy(key => key.Time).Select(key => (JsonNode)new JsonObject { ["time"] = key.Time, ["color"] = Written(key.Color) })]),
    };

    /// <summary>
    /// The color a value of Bevy's <c>Color</c> holds, as sRGB and alpha: written in sRGB, or in
    /// linear light, which is made sRGB; white for another space.
    /// </summary>
    internal static Vector4 ColorOf(JsonNode? color)
    {
        if (color is not JsonObject { Count: 1 } one || one.First().Value is not JsonObject body)
        {
            return Vector4.One;
        }

        var read = new Vector4(
            ParticleNumberRow.Number(body["red"]),
            ParticleNumberRow.Number(body["green"]),
            ParticleNumberRow.Number(body["blue"]),
            ParticleNumberRow.Number(body["alpha"]));
        return one.First().Key switch
        {
            "Srgba" => read,
            "LinearRgba" => new Vector4(Gamma(read.X), Gamma(read.Y), Gamma(read.Z), read.W),
            _ => Vector4.One,
        };
    }

    /// <summary>A value of Bevy's <c>Color</c> holding <paramref name="color"/>, sRGB and alpha.</summary>
    internal static JsonObject Written(Vector4 color) => new()
    {
        ["Srgba"] = new JsonObject { ["red"] = color.X, ["green"] = color.Y, ["blue"] = color.Z, ["alpha"] = color.W },
    };

    /// <summary>A share of linear light as sRGB, as Bevy writes one.</summary>
    private static float Gamma(float linear) =>
        linear <= 0.0031308f ? linear * 12.92f : (1.055f * MathF.Pow(linear, 1f / 2.4f)) - 0.055f;

    private static (Vector4 First, Vector4 Last) Ends(IReadOnlyList<GradientKey> keys) =>
        keys.Count == 0 ? (Vector4.One, Vector4.One) : (keys[0].Color, keys[^1].Color);

    /// <summary>Writes <paramref name="value"/> to every emitter picked; nothing, where a number in it is infinite or not a number.</summary>
    private void Set(JsonNode value, string what)
    {
        if (!ParticleNumberRow.Finite(value))
        {
            return;
        }

        string text = value.ToJsonString();
        Across<ParticleColorRow>(row => row.Part.WriteOn(row.Part.Choice, JsonNode.Parse(text), what));
    }
}

/// <summary>A burst of an emitter: when, how many, how many times and how far apart; once for one time.</summary>
/// <param name="Time">When the first is, in seconds from the cycle's start.</param>
/// <param name="Count">How many each time.</param>
/// <param name="Cycles">How many times in all: 1 once, 0 for as long as the cycle goes on.</param>
/// <param name="Interval">How long between them, in seconds.</param>
public readonly record struct BurstShown(float Time, int Count, int Cycles, float Interval);

/// <summary>An emitter's bursts as a list, one to a line, added and taken away.</summary>
public sealed class ParticleBurstsRow : InspectorRow
{
    internal ParticleBurstsRow(string label, ChoiceViewModel choice)
        : base(label, "bursts") => Choice = choice;

    /// <summary>The emitter's list of bursts, written whole.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>Its bursts, in order.</summary>
    public IReadOnlyList<BurstShown> Bursts => Read(Choice.Value);

    /// <summary>Whether those picked hold other bursts: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether a number is being dragged: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Choice.Editing;
        set => Choice.Editing = value;
    }

    /// <summary>Adds a burst of thirty at the cycle's start, after the others.</summary>
    public void Add() => Edit(list => [.. list, new BurstShown(0f, 30, 1, 0.01f)], "add burst");

    /// <summary>Takes the burst at <paramref name="index"/> away.</summary>
    public void Remove(int index) => Edit(list => [.. list.Where((_, at) => at != index)], "remove burst");

    /// <summary>Gives the burst at <paramref name="index"/> <paramref name="burst"/>.</summary>
    public void Set(int index, BurstShown burst) => Edit(list => [.. list.Select((each, at) => at == index ? burst : each)], "burst");

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleBurstsRow>().Any(peer => !peer.Bursts.SequenceEqual(Bursts));
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The bursts a list's value holds.</summary>
    internal static IReadOnlyList<BurstShown> Read(string value)
    {
        try
        {
            if (JsonNode.Parse(value) is not JsonArray list)
            {
                return [];
            }

            return [.. list.OfType<JsonObject>().Where(one => one.Count == 1).Select(one =>
            {
                JsonNode? body = one.First().Value;
                float time = ParticleNumberRow.Number(body?["time"]);
                int count = (int)ParticleNumberRow.Number(body?["count"]);
                return one.First().Key == "Repeated"
                    ? new BurstShown(time, count, (int)ParticleNumberRow.Number(body?["cycles"]), ParticleNumberRow.Number(body?["interval"]))
                    : new BurstShown(time, count, 1, 0.01f);
            })];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>A list's value holding <paramref name="bursts"/>: a burst once, or repeated.</summary>
    internal static string Written(IReadOnlyList<BurstShown> bursts) => new JsonArray([.. bursts.Select(burst => (JsonNode)(burst.Cycles == 1
        ? new JsonObject { ["Once"] = new JsonObject { ["time"] = Math.Max(0f, burst.Time), ["count"] = Math.Max(0, burst.Count) } }
        : new JsonObject
        {
            ["Repeated"] = new JsonObject
            {
                ["time"] = Math.Max(0f, burst.Time),
                ["count"] = Math.Max(0, burst.Count),
                ["cycles"] = Math.Max(0, burst.Cycles),
                ["interval"] = Math.Max(0.001f, burst.Interval),
            },
        }))]).ToJsonString();

    private void Edit(Func<IReadOnlyList<BurstShown>, IReadOnlyList<BurstShown>> change, string what) =>
        Choice.Picked(each => each.Write(Written(change(Read(each.Value))), what));
}

/// <summary>
/// A module's heading: a field of the emitter's that is there or not, its box putting it there as a
/// module usually starts and taking it away; the rows after it, <see cref="Count"/> of them, its own.
/// </summary>
public sealed class ParticleModuleRow : InspectorRow
{
    /// <summary>What Velocity and Force over Lifetime start as: nothing along each axis, in the emitter's space.</summary>
    internal const string StartingAxes = """{"x":{"Constant":0.0},"y":{"Constant":0.0},"z":{"Constant":0.0},"space":"Local"}""";

    /// <summary>What Color over Lifetime starts as: fading from white to clear.</summary>
    internal const string StartingFade = """{"Gradient":{"keys":[{"time":0.0,"color":{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}},{"time":1.0,"color":{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":0.0}}}]}}""";

    /// <summary>What Size over Lifetime starts as: shrinking from its whole size to nothing.</summary>
    internal const string StartingShrink = """{"Curve":{"keys":[{"time":0.0,"value":1.0},{"time":1.0,"value":0.0}]}}""";

    /// <summary>What Rotation over Lifetime starts as: an eighth of a turn a second.</summary>
    internal const string StartingTurn = """{"Constant":45.0}""";

    /// <summary>What Noise starts as.</summary>
    internal const string StartingNoise = """{"strength":1.0,"frequency":0.5,"scroll_speed":0.5}""";

    /// <summary>What Sub Emitter starts as: fired at every death, taking nothing.</summary>
    internal const string StartingSubEmitter = """{"trigger":"Death","probability":1.0,"inherit_color":false,"inherit_size":false,"inherit_rotation":false,"inherit_lifetime":false,"inherit_velocity":0.0}""";

    /// <summary>What Collision starts as: meeting the planes, sent back as fast as it came, losing nothing, as wide as it is.</summary>
    internal const string StartingCollision = """{"mode":"Planes","collide_with":"","dampen":{"Constant":0.0},"bounce":{"Constant":1.0},"lifetime_loss":{"Constant":0.0},"min_kill_speed":0.0,"max_kill_speed":10000.0,"radius_scale":1.0}""";

    /// <summary>What External Forces starts as: every field it counts felt as hard as it pushes.</summary>
    internal const string StartingExternalForces = """{"multiplier":1.0}""";

    /// <summary>What Trails starts as: behind every particle, a point every fifth of a unit lasting a quarter of its life, as wide as it is and its color, narrowing and fading to nothing at its tail.</summary>
    internal const string StartingTrails = """{"mode":"Particle","ratio":1.0,"lifetime":{"Constant":0.25},"minimum_vertex_distance":0.2,"die_with_particles":true,"ribbon_count":1,"texture_mode":"Stretch","tile_length":1.0,"size_affects_width":true,"size_affects_lifetime":false,"inherit_particle_color":true,"color_over_lifetime":{"Constant":{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}},"width_over_trail":{"Curve":{"keys":[{"time":0.0,"value":1.0,"mode":"Linear"},{"time":1.0,"value":0.0,"mode":"Linear"}]}},"color_over_trail":{"Gradient":{"keys":[{"time":0.0,"color":{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}},{"time":1.0,"color":{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":0.0}}}]}}}""";

    /// <summary>What Texture Sheet Animation starts as: two tiles by two, each gone through once over a particle's life, evenly; at thirty a second where its time is FPS.</summary>
    internal const string StartingSheet = """{"tiles_x":2,"tiles_y":2,"animation":"WholeSheet","row":0,"time_mode":"Lifetime","fps":30.0,"frame_over_time":{"Curve":{"keys":[{"time":0.0,"value":0.0,"mode":"Linear"},{"time":1.0,"value":1.0,"mode":"Linear"}]}},"start_frame":{"Constant":0.0},"cycles":1.0}""";

    private readonly string _starting;

    internal ParticleModuleRow(string label, ChoiceViewModel choice, int count, string starting)
        : base(label, choice.Path)
    {
        Choice = choice;
        Count = count;
        _starting = starting;
    }

    /// <summary>The emitter's field it stands for.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>How many of the rows after it are its.</summary>
    public int Count { get; }

    /// <summary>Whether the emitter holds it.</summary>
    public bool On => Choice.Value is { Length: > 0 } value && value != "null";

    /// <summary>Whether some of those picked hold it and others not.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Puts it there, as it usually starts, or takes it away, on every entity picked.</summary>
    public void SetOn(bool on) =>
        Choice.Picked(each =>
        {
            bool there = each.Value is { Length: > 0 } value && value != "null";
            if (there != on)
            {
                each.Write(on ? _starting : "null", $"{Label} {(on ? "on" : "off")}");
            }
        });

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleModuleRow>().Any(peer => peer.On != On);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }
}

/// <summary>
/// The material file an emitter's particles are drawn with in 3D, as a slot a file is dropped on or
/// picked into, or None: then its texture and blending say how they look. The engine keeps it among
/// the emitter's choices (<c>abyss_core::particles::material</c>): <c>null</c>, or
/// <c>{"material":"effects/smoke.mat","guid":"..."}</c>; a change is held and undone as any enum's,
/// and with several picked, given to each as one change.
/// </summary>
public sealed class ParticleMaterialRow : InspectorRow
{
    private readonly ChoiceViewModel _choice;

    internal ParticleMaterialRow(ChoiceViewModel choice)
        : base("Material", choice.Path) => _choice = choice;

    /// <summary>A slot of the same kind for another material: an emitter's Trail Material, which offers the particles' own.</summary>
    internal ParticleMaterialRow(ChoiceViewModel choice, string label, bool offersSame)
        : base(label, choice.Path)
    {
        _choice = choice;
        OffersSame = offersSame;
    }

    /// <summary>Whether Same as Particles is offered.</summary>
    public bool OffersSame { get; }

    /// <summary>The material file it is drawn with, by its path; empty for none.</summary>
    public string Key => KeyOf(_choice.Value);

    /// <summary>Whether the others picked are drawn with another.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Has it drawn with the material file at <paramref name="path"/>, or none for empty; with several picked, each of them, as one change.</summary>
    public void Set(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Across<ParticleMaterialRow>(row => row.SetHere(path));
    }

    /// <summary>The path a value the engine keeps names, or empty for none.</summary>
    internal static string KeyOf(string value)
    {
        try
        {
            return JsonNode.Parse(value) is not JsonObject named ? string.Empty
                : ParticleEmitterEditor.SaysSame(named) ? ParticleEmitterEditor.SameAsParticles
                : named["material"] is JsonValue path && path.TryGetValue(out string? text) ? text : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleMaterialRow>().Any(peer => peer.Key != Key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    private void SetHere(string path)
    {
        if (path != Key)
        {
            string value = path.Length == 0 ? "null"
                : path == ParticleEmitterEditor.SameAsParticles ? ParticleEmitterEditor.SameValue
                : new JsonObject { ["material"] = path }.ToJsonString();
            _choice.Write(value, $"{_choice.What()} to {(path.Length == 0 ? "none" : path)}");
        }
    }
}

/// <summary>
/// The mesh each particle is drawn as, rendered as a Mesh, as a slot a model is dropped on or a mesh
/// picked into - one of the engine's built-in ones or a model's - or None, which draws nothing. The
/// engine keeps it among the emitter's choices (<c>abyss_core::particles::mesh</c>): <c>null</c>,
/// <c>{"shape":"Cube"}</c>, or <c>{"mesh":"models/rock.gltf#Mesh0/Primitive0","guid":"..."}</c>; a
/// change is held and undone as any enum's, and with several picked, given to each as one change.
/// </summary>
public sealed class ParticleMeshRow : InspectorRow
{
    private readonly ChoiceViewModel _choice;

    internal ParticleMeshRow(ChoiceViewModel choice)
        : base("Mesh", choice.Path) => _choice = choice;

    /// <summary>The mesh it is drawn as, as the Mesh slot names one: a built-in one by its name, a model's by its path and label; empty for none.</summary>
    public string Key => KeyOf(_choice.Value);

    /// <summary>Whether the others picked are drawn as another.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Has it drawn as the mesh <paramref name="key"/> names, or none for empty; with several picked, each of them, as one change.</summary>
    public void Set(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        Across<ParticleMeshRow>(row => row.SetHere(key));
    }

    /// <summary>The key a value the engine keeps names, or empty for none.</summary>
    internal static string KeyOf(string value)
    {
        try
        {
            return JsonNode.Parse(value) is JsonObject named && (named["shape"] ?? named["mesh"]) is JsonValue key && key.TryGetValue(out string? text) ? text : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleMeshRow>().Any(peer => peer.Key != Key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    private void SetHere(string key)
    {
        if (key != Key)
        {
            // A model's mesh has its label after a #; a built-in one is its name alone.
            string value = key.Length == 0
                ? "null"
                : new JsonObject { [key.Contains('#', StringComparison.Ordinal) ? "mesh" : "shape"] = key }.ToJsonString();
            _choice.Write(value, $"{_choice.What()} to {(key.Length == 0 ? "none" : key)}");
        }
    }
}

/// <summary>
/// A box giving a particle's number its axes apart, or taking them away: 3D Start Size, 3D Start
/// Rotation, a module's Separate Axes. What it stands for is the emitter's field that is there or
/// not - <c>Option</c> in the engine - holding the axes besides the one the number is: Y and Z of a
/// size, the number being X; X and Y of a turn, the number being about Z. Ticked, a size's axes start
/// as the number is now and a turn's as none, so nothing changes until one of them is.
/// </summary>
public sealed class ParticleAxesRow : InspectorRow
{
    private readonly ChoicePart _number;
    private readonly string? _starting;
    private readonly IReadOnlyList<string> _axes;

    internal ParticleAxesRow(string label, ChoiceViewModel choice, ChoicePart number, string? starting, IReadOnlyList<string> axes)
        : base(label, choice.Path)
    {
        Choice = choice;
        _number = number;
        _starting = starting;
        _axes = axes;
    }

    /// <summary>The emitter's field it stands for.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>Whether the emitter's number has its axes apart.</summary>
    public bool On => Choice.Value is { Length: > 0 } value && value != "null";

    /// <summary>Whether some of those picked have them apart and others not.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Gives the number its axes apart, or takes them away, on every entity picked, as one change.</summary>
    public void SetOn(bool on) => Across<ParticleAxesRow>(row => row.SetHere(on));

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleAxesRow>().Any(peer => peer.On != On);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    private void SetHere(bool on)
    {
        if (on == On)
        {
            return;
        }

        string value = "null";
        if (on)
        {
            JsonNode starting = _starting is null ? _number.Read()?.DeepClone() ?? JsonNode.Parse("""{"Constant":1.0}""")! : JsonNode.Parse(_starting)!;
            var axes = new JsonObject();
            foreach (string axis in _axes)
            {
                axes[axis] = starting.DeepClone();
            }

            value = axes.ToJsonString();
        }

        Choice.Write(value, $"{Label} {(on ? "on" : "off")}");
    }
}

/// <summary>
/// The physics package whose colliders an emitter's particles meet in World mode, by its id, or Auto:
/// the one that suits it, 2D for one drawn flat and 3D for one that is not. What it may be is what
/// the world has registered (<see cref="WorldParticles.Colliders"/>); one named that is not
/// registered - its package not installed - is met by nothing.
/// </summary>
public sealed class ParticleColliderRow : InspectorRow
{
    private readonly Func<bool> _flat;

    internal ParticleColliderRow(string label, string code, ChoicePart part, Func<bool> flat)
        : base(label, code)
    {
        Part = part;
        _flat = flat;
    }

    /// <summary>Where it is.</summary>
    public ChoicePart Part { get; }

    /// <summary>Whether the emitter holds it: not while its module is off.</summary>
    public bool There => Part.Read() is JsonValue;

    /// <summary>The id of the package it names; empty for Auto.</summary>
    public string Id => Part.Read() is JsonValue value && value.TryGetValue(out string? text) ? text : string.Empty;

    /// <summary>Whether the emitter is drawn flat, and on Auto meets a 2D package.</summary>
    public bool Flat => _flat();

    /// <summary>Whether the others picked name another.</summary>
    public bool Mixed { get; private set; }

    /// <summary>
    /// What it is shown as among <paramref name="providers"/>: Auto and the one that suits it, or none;
    /// a package by its name; one not registered by its id, not installed.
    /// </summary>
    public string Shown(IReadOnlyList<ParticleColliderProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        if (Id.Length == 0)
        {
            return providers.FirstOrDefault(provider => provider.Flat == Flat) is { Id: not null } suited
                ? $"Auto ({suited.Name})"
                : "Auto (none installed)";
        }

        return providers.FirstOrDefault(provider => provider.Id == Id) is { Id: not null } named
            ? named.Name
            : $"{Id} (not installed)";
    }

    /// <summary>Has it meet the package <paramref name="id"/>, or Auto for empty; with several picked, each of them, as one change.</summary>
    public void Set(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Across<ParticleColliderRow>(row =>
        {
            if (row.Id != id)
            {
                row.Part.WriteOn(row.Part.Choice, JsonValue.Create(id), Label);
            }
        });
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<ParticleColliderRow>().Any(peer => peer.Id != Id);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }
}

/// <summary>
/// The emitter's sub-emitters - each emitter under it with a Sub Emitter module whose nearest emitter
/// above is it - by name and what fires each, as the last capture read them; with them, drawn by the
/// panel, an Add menu that makes one under it. Shown while one entity is picked.
/// </summary>
public sealed class SubEmittersRow : InspectorRow
{
    private readonly InspectorViewModel _inspector;
    private readonly Func<bool> _flat;

    internal SubEmittersRow(InspectorViewModel inspector, Func<bool> flat)
        : base("Sub Emitters", "sub_emitters")
    {
        _inspector = inspector;
        _flat = flat;
    }

    /// <summary>Whether the emitter is drawn flat, as a sub-emitter added under it is too.</summary>
    public bool Flat => _flat();

    /// <summary>Its sub-emitters, in the order they are under it.</summary>
    public IReadOnlyList<SubEmitterSnapshot> SubEmitters => _inspector.SubEmitters;

    /// <summary>The entity the emitter is on, which a sub-emitter added is made under.</summary>
    public ulong Emitter => _inspector.Entity;

    /// <summary>Whether one entity is picked, as the list is of one emitter's.</summary>
    public bool Single => _inspector.Several == 0;
}

