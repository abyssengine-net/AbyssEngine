using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The camera: its projection, then Field of View or Size, then the clipping planes, and under them
/// the rest of the camera as the generic editor shows it.
/// </summary>
/// <remarks>
/// <para>
/// <b>One section for what Bevy keeps in three components</b>: <c>Camera3d</c>, which is what Add
/// Component puts on an entity and brings the other two, <c>Camera</c>, and <c>Projection</c>.
/// A 2D camera, Bevy's <c>Camera2d</c> in place of <c>Camera3d</c>, is shown in the same section,
/// its header saying 2D: orthographic, a world unit to a pixel until a Size is set.
/// </para>
/// <para>
/// <b>The projection's rows</b>: the list, then Size when it is orthographic or Field of View when
/// it is perspective, then Clipping Planes, Near above Far. See <see cref="ProjectionRow"/>.
/// </para>
/// <para>
/// <b>Exposure</b> under them, Bevy's <c>Exposure</c>, a component of its own that the renderer
/// brings to a 3D camera: its EV100, which the engine's table for it names, since reflection cannot
/// see into it.
/// </para>
/// <para>
/// <b>And how it draws</b>, which Bevy keeps in components of their own that every camera is given
/// as it is made (bevy_render 0.19.1, <c>src/camera.rs:65-68</c>; bevy_core_pipeline 0.19.1,
/// <c>src/core_3d/mod.rs:104-108</c>, <c>src/core_2d/mod.rs:53-57</c>): MSAA, Tonemapping and Deband
/// Dither, each a list, and a 3D camera's Color Grading, headed, under the camera's own fields.
/// </para>
/// <para>
/// The rest of <c>Camera</c> and <c>Camera3d</c> follows as it was, a field at a time; what else a
/// projection holds of Bevy's — an orthographic one's scale and origin, a perspective one's oblique
/// clip plane — is in the Debug view, as the whole of a component always is, and so is what Bevy
/// works out for itself, a camera's matrices and the size of what it draws into.
/// </para>
/// </remarks>
public sealed class CameraEditor : ComponentEditor
{
    /// <inheritdoc/>
    public override string Title => "Camera";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } =
        ["Camera3d", "Camera", "Projection", "Exposure", "CullingMask", "Camera2d", "Msaa", "Tonemapping", "DebandDither", "ColorGrading"];

    /// <inheritdoc/>
    /// <remarks>
    /// A camera without a projection Bevy's way — a custom one of a game's, not an enum of Bevy's
    /// projections — shows the fields of all three, as they come.
    /// </remarks>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Projection("Projection", "Projection") is { } projection
            ?
            [
                projection,
                .. Exposure(rows),
                .. Culling(rows),
                .. Rest(rows, "Camera"),
                .. Rest(rows, "Camera3d"),
                .. Rest(rows, "Camera2d"),
                .. Whole(rows, "Msaa", "MSAA"),
                .. Whole(rows, "Tonemapping", "Tonemapping"),
                .. Whole(rows, "DebandDither", "Deband Dither"),
                .. Headed(rows, "ColorGrading", "Color Grading"),
            ]
            : null;

    /// <summary>A component that is an enum, as one list under its name; nothing where the camera has none.</summary>
    private static IEnumerable<InspectorRow> Whole(InspectorRows rows, string component, string label) =>
        rows.Choice(component, string.Empty, label) is { } whole ? [whole] : [];

    /// <summary>A component's fields under a heading of its own; nothing where the camera has none.</summary>
    private static IEnumerable<InspectorRow> Headed(InspectorRows rows, string component, string heading) =>
        rows.Fields(component, heading) is { } fields ? [fields] : [];

    /// <inheritdoc/>
    /// <remarks>
    /// A camera and a 2D camera, Bevy's <c>Camera3d</c> and <c>Camera2d</c>; neither to an entity that is
    /// a camera already, which cannot be both.
    /// </remarks>
    protected internal override string? Offered(string component, IReadOnlySet<string> carried) =>
        carried.Contains("Camera") ? null : component switch
        {
            "Camera3d" => Title,
            "Camera2d" => "Camera 2D",
            _ => null,
        };

    /// <inheritdoc/>
    /// <remarks>2D for a 2D camera; nothing for a 3D one, which is what a camera is unless it says.</remarks>
    protected internal override string? Detail(IReadOnlyList<ComponentViewModel> members) =>
        members.Any(member => member.Name == "Camera2d") ? "2D" : null;

    private static IEnumerable<InspectorRow> Exposure(InspectorRows rows) =>
        rows.Numbers("Exposure", "ev100", "Exposure") is { } exposure ? [exposure] : [];

    /// <summary>The layers it draws, as a list of their names to tick: the engine's <c>CullingMask</c>, which every camera has.</summary>
    private static IEnumerable<InspectorRow> Culling(InspectorRows rows) =>
        rows.Numbers("CullingMask", "mask", "Culling Mask") is { } culling ? [culling] : [];

    private static IEnumerable<InspectorRow> Rest(InspectorRows rows, string component) =>
        rows.Fields(component) is { } fields ? [fields] : [];
}

/// <summary>
/// Bevy's <c>Projection</c> as the inspector shows one: which projection, then its field of view
/// in degrees or its size, then its clipping planes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Field of View is degrees</b>, top to bottom, where Bevy keeps radians (bevy_camera 0.19.1,
/// <c>src/projection.rs:284-287</c>), and slides between a hundred-thousandth of a degree and 179.
/// </para>
/// <para>
/// <b>Size is half the height the camera sees, in world units.</b> Bevy keeps no such number: an
/// orthographic projection has a scaling mode and a scale, and works out from them and the view
/// the area it sees (<c>src/projection.rs:613</c>, <c>:625</c>, <c>:633</c> and <c>:693-738</c>).
/// Setting a size makes the scaling mode <c>FixedVertical</c>, whose height is kept whatever the
/// view's size (<c>:546-550</c>), at twice the size over the scale, so the scale a game zooms by is
/// kept. Read back, a <c>FixedVertical</c> is its height times the scale over two, and any other
/// mode is half the height of the area Bevy worked out.
/// </para>
/// <para>
/// <b>Orthographic starts at a Size of 5</b>, ten world units top to bottom. Bevy's own 3D
/// orthographic projection is one world unit to a pixel (<c>src/projection.rs:524-534</c> and
/// <c>:782-791</c>), which shows a scene a few units across as a speck. Perspective starts as
/// Bevy's, a working camera already.
/// </para>
/// <para>
/// <b>The clipping planes carry over</b> from one projection to the other, so a camera keeps one
/// near plane and one far plane whatever the projection, where Bevy's two projections each have
/// their own: a far plane set to 500 stays 500. A near plane at or behind the camera, which an
/// orthographic projection may have and a perspective one cannot draw with, is Bevy's own for the
/// perspective one instead.
/// </para>
/// <para>
/// Each is written as the whole projection, by name, as any enum is (<see cref="ChoiceViewModel"/>),
/// in the engine's 32-bit numbers so the world writes back the text it was given, and held as any
/// enum is while somebody is choosing or dragging.
/// </para>
/// </remarks>
public sealed class ProjectionRow : InspectorRow
{
    /// <summary>What Bevy calls its perspective projection.</summary>
    public const string Perspective = "Perspective";

    /// <summary>What Bevy calls its orthographic projection.</summary>
    public const string Orthographic = "Orthographic";

    /// <summary>What a camera made orthographic here starts at; see the remarks.</summary>
    public const double StartingSize = 5;

    private readonly ChoiceViewModel _choice;

    /// <summary>The value the numbers were last read from, and what they read.</summary>
    private string? _read;
    private Numbers _numbers;

    internal ProjectionRow(string label, ChoiceViewModel choice)
        : base(label, choice.Name)
    {
        _choice = choice;
        Projection = new Kind(this);
        FieldOfViewPart = new Measure(this, row => row.FieldOfView, row => row.FieldOfViewMixed, (row, value) => row.SetFieldOfView(value));
        SizePart = new Measure(this, row => row.Size, row => row.SizeMixed, (row, value) => row.SetSize(value));
        NearPart = new Measure(this, row => row.Near, row => row.NearMixed, (row, value) => row.SetNear(value));
        FarPart = new Measure(this, row => row.Far, row => row.FarMixed, (row, value) => row.SetFar(value));
    }

    /// <summary>
    /// The list, as Copy and Paste reach it: <c>Enum:</c> and the projection, as an enum's is, since
    /// Bevy's projection is an enum.
    /// </summary>
    public ICopyable Projection { get; }

    /// <summary>Field of View, as Copy and Paste reach it: the degrees shown.</summary>
    public ICopyable FieldOfViewPart { get; }

    /// <summary>Size, as Copy and Paste reach it.</summary>
    public ICopyable SizePart { get; }

    /// <summary>Near, as Copy and Paste reach it.</summary>
    public ICopyable NearPart { get; }

    /// <summary>Far, as Copy and Paste reach it.</summary>
    public ICopyable FarPart { get; }

    /// <summary>Field of View's ends: a hundred-thousandth of a degree, and 179.</summary>
    public static FieldRange FieldOfViewRange { get; } = new(0.00001, 179);

    /// <summary>What the projection can be, in the order Bevy declares them.</summary>
    public IReadOnlyList<ChoiceVariant> Variants => _choice.Variants;

    /// <summary>The projection it is, or null where the value says nothing.</summary>
    public string? Variant => _choice.Variant;

    /// <summary>Whether Bevy works it out, so it is shown and not chosen.</summary>
    public bool Computed => _choice.Computed;

    /// <summary>
    /// Whether somebody is choosing a projection or dragging one of its numbers; set by the panel.
    /// </summary>
    /// <remarks>Holds the value against the world as an enum's open list does.</remarks>
    public bool Editing
    {
        get => _choice.Editing;
        set => _choice.Editing = value;
    }

    /// <summary>The field of view, top to bottom, in degrees; null unless it is perspective.</summary>
    public double? FieldOfView => Read().FieldOfView;

    /// <summary>Half the height it sees, in world units; null unless it is orthographic.</summary>
    public double? Size => Read().Size;

    /// <summary>How near the camera it starts drawing, in world units; null where it has no such plane.</summary>
    public double? Near => Read().Near;

    /// <summary>How far from the camera it stops drawing, in world units; null where it has no such plane.</summary>
    public double? Far => Read().Far;

    /// <summary>
    /// With several cameras picked, whether their projections differ: the list shows a dash, and
    /// neither Field of View nor Size is shown, as some have one and some the other. False while one
    /// is picked.
    /// </summary>
    public bool Mixed { get; private set; }

    /// <summary>With several cameras picked, whether their fields of view differ.</summary>
    public bool FieldOfViewMixed { get; private set; }

    /// <summary>With several cameras picked, whether their sizes differ.</summary>
    public bool SizeMixed { get; private set; }

    /// <summary>With several cameras picked, whether their near planes differ.</summary>
    public bool NearMixed { get; private set; }

    /// <summary>With several cameras picked, whether their far planes differ.</summary>
    public bool FarMixed { get; private set; }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        ProjectionRow[] others = [.. peers.OfType<ProjectionRow>()];
        Mixed = others.Any(other => other.Variant != Variant);
        FieldOfViewMixed = others.Any(other => other.FieldOfView != FieldOfView);
        SizeMixed = others.Any(other => other.Size != Size);
        NearMixed = others.Any(other => other.Near != Near);
        FarMixed = others.Any(other => other.Far != Far);
    }

    /// <summary>
    /// Makes it another projection: Bevy's, orthographic at a Size of 5, with the clipping planes
    /// as they were; with several picked, each of them that is another, with its own planes.
    /// </summary>
    /// <param name="variant">One of <see cref="Variants"/>.</param>
    /// <returns>Whether anything was asked of the world: not for the one it is, or one that cannot be chosen.</returns>
    public bool Choose(string variant)
    {
        bool chosen = false;
        Across<ProjectionRow>(row => chosen |= row.ChooseHere(variant));
        return chosen;
    }

    private bool ChooseHere(string variant)
    {
        ChoiceVariant? found = Variants.FirstOrDefault(each => each.Name == variant);
        if (found?.Value is not string starting || variant == Variant)
        {
            return false;
        }

        if (Parse(starting) is not (JsonObject root, string _, JsonObject content))
        {
            return _choice.ChooseHere(variant);
        }

        if (variant == Orthographic)
        {
            content["scaling_mode"] = FixedVertical(StartingSize * 2);
        }

        if (Far is { } far && content.ContainsKey("far"))
        {
            content["far"] = F32(far);
        }

        if (Near is { } near && content.ContainsKey("near") && (variant != Perspective || near > 0))
        {
            content["near"] = F32(near);
        }

        return _choice.Write(root.ToJsonString(), $"{_choice.What()} to {variant}");
    }

    /// <summary>Sets the field of view, in degrees, held inside <see cref="FieldOfViewRange"/>.</summary>
    public void SetFieldOfView(double degrees) => Across<ProjectionRow>(row => row.FieldOfViewHere(degrees));

    private void FieldOfViewHere(double degrees)
    {
        if (WithFieldOfView(_choice.Value, degrees) is { } written)
        {
            _choice.Write(written, $"{_choice.What()}.fov");
        }
    }

    /// <summary>
    /// A projection's value with its field of view set, in degrees, held inside
    /// <see cref="FieldOfViewRange"/>; null for one that is not perspective, or a number that is not
    /// one. What the Field of View row and a camera's handles in the Scene panel write.
    /// </summary>
    internal static string? WithFieldOfView(string value, double degrees)
    {
        if (!double.IsFinite(degrees) || Parse(value) is not (JsonObject root, Perspective, JsonObject content))
        {
            return null;
        }

        content["fov"] = F32(FieldOfViewRange.Clamp(degrees) * Math.PI / 180);
        return root.ToJsonString();
    }

    /// <summary>Sets the size, half the height it sees in world units, as a height Bevy keeps.</summary>
    public void SetSize(double size) => Across<ProjectionRow>(row => row.SizeHere(size));

    private void SizeHere(double size)
    {
        if (WithSize(_choice.Value, size) is { } written)
        {
            _choice.Write(written, $"{_choice.What()}.scaling_mode");
        }
    }

    /// <summary>
    /// A projection's value with its size set, half the height it sees in world units, as a height
    /// Bevy keeps; null for one that is not orthographic, or a number that is not one. What the Size
    /// row and a camera's handles in the Scene panel write.
    /// </summary>
    internal static string? WithSize(string value, double size)
    {
        if (!double.IsFinite(size) || Parse(value) is not (JsonObject root, Orthographic, JsonObject content))
        {
            return null;
        }

        // The scale a game zooms by is kept, and the height set over it; one that could not be
        // divided by is put back to Bevy's.
        double? kept = Number(content["scale"]);
        double scale = kept is { } zoom && double.IsFinite(zoom) && zoom != 0 ? zoom : 1;
        if (kept != scale)
        {
            content["scale"] = F32(scale);
        }

        content["scaling_mode"] = FixedVertical(size * 2 / scale);
        return root.ToJsonString();
    }

    /// <summary>Sets how near the camera it starts drawing.</summary>
    public void SetNear(double distance) => Across<ProjectionRow>(row => row.SetPlane("near", distance));

    /// <summary>Sets how far from the camera it stops drawing.</summary>
    public void SetFar(double distance) => Across<ProjectionRow>(row => row.SetPlane("far", distance));

    private void SetPlane(string plane, double distance)
    {
        if (double.IsFinite(distance))
        {
            Write(null, plane, content => content[plane] = F32(distance));
        }
    }

    /// <summary>Writes the projection with one thing in it changed, if it is the projection that holds it.</summary>
    /// <param name="variant">The projection it has to be, or null for either.</param>
    /// <param name="part">What the code calls what changed, for the undo menu.</param>
    /// <param name="change">The change, made to what the projection holds.</param>
    private void Write(string? variant, string part, Action<JsonObject> change)
    {
        if (Parse(_choice.Value) is not (JsonObject root, string held, JsonObject content)
            || (variant is not null && held != variant)
            || (variant is null && !content.ContainsKey(part)))
        {
            return;
        }

        change(content);
        _choice.Write(root.ToJsonString(), $"{_choice.What()}.{part}");
    }

    /// <summary>The numbers shown, read again only when the value is another one.</summary>
    private Numbers Read()
    {
        string value = _choice.Value;
        if (ReferenceEquals(value, _read))
        {
            return _numbers;
        }

        _read = value;
        _numbers = default;

        if (Parse(value) is (_, string variant, JsonObject content))
        {
            _numbers = new Numbers(
                variant == Perspective && Number(content["fov"]) is { } radians ? radians * 180 / Math.PI : null,
                variant == Orthographic ? SizeOf(content) : null,
                Number(content["near"]),
                Number(content["far"]));
        }

        return _numbers;
    }

    /// <summary>Half the height an orthographic projection sees; see the remarks.</summary>
    private static double? SizeOf(JsonObject content)
    {
        double scale = Number(content["scale"]) ?? 1;

        if (content["scaling_mode"] is JsonObject { Count: 1 } mode
            && mode["FixedVertical"] is JsonObject kept
            && Number(kept["viewport_height"]) is { } height)
        {
            return height * scale / 2;
        }

        // Whatever else keeps it, the height Bevy worked out is what it sees.
        return content["area"] is JsonObject area
            && area["min"] is JsonArray { Count: 2 } min
            && area["max"] is JsonArray { Count: 2 } max
            && Number(min[1]) is { } bottom
            && Number(max[1]) is { } top
                ? (top - bottom) / 2
                : null;
    }

    /// <summary>A projection's value taken apart: the whole, the variant it holds, and what that holds.</summary>
    private static (JsonObject Root, string Variant, JsonObject Content)? Parse(string value)
    {
        try
        {
            return JsonNode.Parse(value) is JsonObject { Count: 1 } root && root.First() is { Value: JsonObject content } held
                ? (root, held.Key, content)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static double? Number(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out double number)
            ? number
            : null;

    /// <summary>A number as the engine's 32-bit one, so the world writes back the text it was given.</summary>
    private static JsonValue F32(double value) => JsonValue.Create((float)value);

    private static JsonObject FixedVertical(double height) =>
        new() { ["FixedVertical"] = new JsonObject { ["viewport_height"] = F32(height) } };

    private readonly record struct Numbers(double? FieldOfView, double? Size, double? Near, double? Far);

    /// <summary>The projection's list, as Copy and Paste reach it; see <see cref="Projection"/>.</summary>
    private sealed class Kind(ProjectionRow row) : ICopyable
    {
        public string? Copied => row.Mixed || row.Variant is not { } variant ? null : CopiedText.Enum(Words.Of(variant));

        public string? WhyNotPasted(string? text)
        {
            if (row.Computed)
            {
                return Copying.Unsettable;
            }

            if (!CopiedText.TryEnum(text, out string name))
            {
                return $"The clipboard holds no projection: it takes one as {CopiedText.Enum(Orthographic)}.";
            }

            return Named(name) switch
            {
                null => $"{name} is not a projection it can be.",
                { } found when !ChoiceViewModel.CanChoose(found) => $"{Words.Of(found.Name)} cannot be chosen: a field of it has no value to start from.",
                _ => null,
            };
        }

        public bool Paste(string text)
        {
            if (WhyNotPasted(text) is not null || !CopiedText.TryEnum(text, out string name) || Named(name) is not { } found)
            {
                return false;
            }

            row.Choose(found.Name);
            return true;
        }

        private ChoiceVariant? Named(string name) =>
            row.Variants.FirstOrDefault(variant => Words.Of(variant.Name) == name) ?? row.Variants.FirstOrDefault(variant => variant.Name == name);
    }

    /// <summary>One of the projection's numbers, as Copy and Paste reach it: a 32-bit number, as Bevy keeps it.</summary>
    private sealed class Measure(
        ProjectionRow row,
        Func<ProjectionRow, double?> read,
        Func<ProjectionRow, bool> mixed,
        Action<ProjectionRow, double> set) : ICopyable
    {
        public string? Copied => mixed(row) || read(row) is not { } value ? null : CopiedText.Number(value, FieldKind.F32);

        public string? WhyNotPasted(string? text) =>
            row.Computed ? Copying.Unsettable
            : text is null ? Copying.NoText
            : read(row) is null ? "The camera is not the projection that holds it."
            : CopiedText.TryNumber(text, FieldKind.F32, out _) ? null
            : "The clipboard holds no number.";

        public bool Paste(string text)
        {
            if (WhyNotPasted(text) is not null || !CopiedText.TryNumber(text, FieldKind.F32, out FieldValue value))
            {
                return false;
            }

            set(row, value.Number);
            return true;
        }
    }
}
