using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Bevy's <c>Sprite</c>, its <c>Anchor</c> pivot, and the engine's <c>SortingOrder</c>,
/// <c>SpriteSize</c> and <c>SpriteShading</c> as one section: Image, Material, Color, Flip, Draw
/// Mode, Size, Pivot, Sorting Layer and Order in Layer.
/// </summary>
/// <remarks>
/// <para>
/// Image is a slot that takes an image file or one of the engine's five white shapes
/// (<see cref="SpriteImageRow"/>), and Material one that takes a material file running a sprite's
/// shader (<see cref="SpriteMaterialRow"/>). Color tints it, and Flip mirrors it across X and Y. Draw Mode is
/// Bevy's <c>image_mode</c> under the usual names where Bevy's differ (Simple for <c>Auto</c>, Scaled
/// for <c>Scale</c>), with the chosen mode's numbers below, a sliced sprite's border among them. Size
/// is its drawn size in world units, the image's own (pixels over Pixels Per Unit) until one is typed
/// (<see cref="SpriteSizeRow"/>). Pivot is the point it rotates about and is placed by, one of the
/// nine edges and corners or as numbers (<see cref="PivotRow"/>).
/// </para>
/// <para>
/// Sorting Layer lists the game's layers by name, ending with Add Sorting Layer..., which opens
/// Project Settings at them; Order in Layer is a whole number, higher drawn over lower within the
/// layer (<see cref="SortingLayersViewModel"/>). Every sprite has both, Default and zero, since
/// Bevy's <c>Sprite</c> requires the engine's <c>SortingOrder</c>. The texture atlas and image
/// rectangle are set by a sheet's slice and are in the Debug view.
/// </para>
/// </remarks>
public sealed class SpriteEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Sprite";

    /// <summary>The engine's name for its pivot.</summary>
    public const string PivotComponent = "Anchor";

    /// <summary>The engine's name for its sorting layer and order in it.</summary>
    public const string SortingComponent = "SortingOrder";

    /// <summary>The engine's name for the size it is given.</summary>
    public const string SizeComponent = SpriteSizeRow.Component;

    /// <summary>The engine's name for where it keeps the material file it is drawn with.</summary>
    public const string MaterialComponent = "SpriteShading";

    /// <summary>What Draw Mode calls Bevy's image modes, where a sprite's draw modes are known by other names.</summary>
    public static IReadOnlyDictionary<string, string> DrawModes { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal) { ["Auto"] = "Simple", ["Scale"] = "Scaled" };

    /// <inheritdoc/>
    public override string Title => "Sprite";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component, PivotComponent, SortingComponent, SizeComponent, MaterialComponent];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.ChoiceOf(Component, SpriteImageRow.Path) is { } image
        && rows.Choice(Component, "color", "Color") is { } color
        && rows.Ticks(Component, "Flip", ("flip_x", "X"), ("flip_y", "Y")) is { } flip
        && rows.Choice(Component, "image_mode", "Draw Mode", DrawModes) is { } mode
        && rows.ChoiceOf(SizeComponent, SpriteSizeRow.Path) is { } size
        && rows.FieldOf(PivotComponent, PivotRow.Field) is ({ } anchor, { } pivot)
        && rows.Numbers(SortingComponent, "layer", "Sorting Layer") is { } layer
        && rows.Numbers(SortingComponent, "order", "Order in Layer") is { } order
            ? Rows(new SpriteImageRow(image), rows.ChoiceOf(MaterialComponent, SpriteMaterialRow.Path), color, flip, mode, new SpriteSizeRow(size), anchor, pivot, rows, layer, order)
            : null;

    /// <summary>
    /// The section's rows, its Material under its Image where the engine keeps one, and its Pivot told
    /// of its Image, whose slice it then shows.
    /// </summary>
    private static InspectorRow[] Rows(SpriteImageRow image, ChoiceViewModel? material, InspectorRow color, InspectorRow flip, InspectorRow mode, SpriteSizeRow size, ComponentViewModel anchor, FieldViewModel pivot, InspectorRows rows, InspectorRow layer, InspectorRow order) =>
        material is null
            ? [image, color, flip, mode, size, new PivotRow("Pivot", rows.Inspector, anchor, pivot, image), layer, order]
            : [image, new SpriteMaterialRow(material), color, flip, mode, size, new PivotRow("Pivot", rows.Inspector, anchor, pivot, image), layer, order];
}

/// <summary>
/// The material file a sprite is drawn with, as a slot a file running a sprite's shader is dropped
/// on or picked into, or None: then it is drawn as it is.
/// </summary>
/// <remarks>
/// The engine keeps it beside the sprite, among the choices of its <c>SpriteShading</c> (see
/// <c>abyss_core::sprite::material</c>): <c>null</c>, or <c>{"material":"effects/flash.mat","guid":"..."}</c>.
/// So a change is held and undone as any enum's is, and with several picked, given to each as one
/// change.
/// </remarks>
public sealed class SpriteMaterialRow : InspectorRow
{
    /// <summary>Where the sprite keeps its material among the choices of its material component.</summary>
    public const string Path = "material";

    private readonly ChoiceViewModel _choice;

    internal SpriteMaterialRow(ChoiceViewModel choice)
        : base("Material", Path) => _choice = choice;

    /// <summary>The material file it is drawn with, by its path; empty for none.</summary>
    public string Key => ParticleMaterialRow.KeyOf(_choice.Value);

    /// <summary>Whether the others picked are drawn with another.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Has it drawn with the material file at <paramref name="path"/>, or none for empty; with several picked, each of them, as one change.</summary>
    public void Set(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Across<SpriteMaterialRow>(row => row.SetHere(path));
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<SpriteMaterialRow>().Any(peer => peer.Key != Key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    private void SetHere(string path)
    {
        if (path != Key)
        {
            string value = path.Length == 0 ? "null" : new JsonObject { ["material"] = path }.ToJsonString();
            _choice.Write(value, $"{_choice.What()} to {(path.Length == 0 ? "none" : path)}");
        }
    }
}

/// <summary>
/// An enum of a component's under a name of the editor's choosing, its variants called as the editor
/// says where they are known by other names: a sprite's Color, and its Draw Mode.
/// </summary>
/// <remarks>
/// The enum is the component's own, so it is chosen, held, edited and undone exactly as it is in the
/// generic editor, the numbers of the variant it holds under it.
/// </remarks>
public sealed class ChoiceRow : InspectorRow
{
    private readonly IReadOnlyDictionary<string, string>? _names;

    internal ChoiceRow(string label, ChoiceViewModel choice, IReadOnlyDictionary<string, string>? names = null)
        : base(label, choice.Path)
    {
        Choice = choice;
        _names = names;
    }

    /// <summary>The enum.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>What the row calls a variant: the editor's name for it, or its own as words.</summary>
    /// <param name="variant">The variant, as the enum declares it.</param>
    public string NameOf(string variant) => _names?.GetValueOrDefault(variant) ?? Words.Of(variant);
}

/// <summary>Switches on one line, each a field of the component's: a sprite's Flip, X and Y.</summary>
/// <remarks>Each is the field's own, so it is switched, held and undone as it is in the generic editor.</remarks>
public sealed class TicksRow : InspectorRow
{
    internal TicksRow(string label, IReadOnlyList<(string Label, FieldViewModel Field)> ticks)
        : base(label, string.Join(',', ticks.Select(tick => tick.Field.Name))) => Ticks = ticks;

    /// <summary>Each switch, by what the row calls it, and the field it switches.</summary>
    public IReadOnlyList<(string Label, FieldViewModel Field)> Ticks { get; }
}

/// <summary>
/// The image a sprite draws, as a slot: an image file dropped on it or picked, one of the engine's
/// white shapes picked, or none.
/// </summary>
/// <remarks>
/// <para>
/// The sprite's <c>image</c>, which the engine keeps as one of its choices (see
/// <c>abyss_core::sprite</c>): <c>null</c>, <c>{"shape":"Circle"}</c> or
/// <c>{"image":"sprites/hero.png"}</c>, and a slice of an image cut into them by its identity,
/// <c>{"image":"sprites/coins.png","slice":"..."}</c>. So a change to it is held and undone as any
/// enum's is, and with several picked, it is given to each of them as one change.
/// </para>
/// </remarks>
public sealed class SpriteImageRow : InspectorRow
{
    /// <summary>Where the sprite keeps its image among its choices.</summary>
    public const string Path = "image";

    private readonly ChoiceViewModel _choice;

    /// <summary>The part of its component's value the image is held in, for one held inside a value; null for one that is the whole value.</summary>
    private readonly ChoicePart? _part;

    internal SpriteImageRow(ChoiceViewModel choice)
        : base("Image", Path) => _choice = choice;

    /// <summary>
    /// A slot of the same kind for an image held inside one of a component's values: a Terrain
    /// layer's maps, each an image file alone, never a shape or a slice.
    /// </summary>
    internal SpriteImageRow(ChoicePart part, string label, string code, string tip)
        : base(label, code)
    {
        _choice = part.Choice;
        _part = part;
        Tip = tip;
        Slices = false;
        OffersShapes = false;
    }

    /// <summary>
    /// A slot of the same kind for another image a component keeps among its choices: a particle
    /// emitter's Texture, which takes an image file or one of the engine's shapes, and no slice.
    /// </summary>
    internal SpriteImageRow(ChoiceViewModel choice, string label, string empty, string tip, bool offersSame = false, bool offersShapes = true, bool cubemaps = false, bool volumes = false)
        : base(label, choice.Path)
    {
        _choice = choice;
        Empty = empty;
        Tip = tip;
        Slices = false;
        OffersSame = offersSame;
        OffersShapes = offersShapes && !cubemaps && !volumes;
        Cubemaps = cubemaps;
        Volumes = volumes;
    }

    /// <summary>
    /// Whether it takes only an image imported as a Cubemap, as a skybox does, where every other slot
    /// takes any image but those.
    /// </summary>
    public bool Cubemaps { get; }

    /// <summary>
    /// Whether it takes only an image imported as a 3D texture, as a fog volume's density does, where
    /// every other slot takes any image but those.
    /// </summary>
    public bool Volumes { get; }

    /// <summary>Whether Same as Particles is offered, as an emitter's Trail Texture offers its own texture.</summary>
    public bool OffersSame { get; }

    /// <summary>Whether the engine's shapes are offered beside the project's images: not for a Tilemap's tile set, which is cut into tiles.</summary>
    public bool OffersShapes { get; } = true;

    /// <summary>What the slot says while it holds nothing: None for a sprite, which then draws nothing.</summary>
    public string Empty { get; } = "None";

    /// <summary>What the slot's name says of it, hovered.</summary>
    public string Tip { get; } = "The image it draws: drop an image here, or pick one of the engine's shapes or the project's images with the button";

    /// <summary>Whether a slice of an image cut into them is offered, as a sprite draws one.</summary>
    public bool Slices { get; } = true;

    /// <summary>What comes between an image's path and a slice's identity in a <see cref="Key"/>.</summary>
    public const string SliceMark = "#slice=";

    /// <summary>The engine's five white shapes, by their names, in the order the 2D Object menu lists them.</summary>
    public static IReadOnlyList<string> Shapes { get; } = ["Square", "Circle", "Capsule", "Triangle", "Hexagon"];

    /// <summary>
    /// What it draws, as a scene names it: a shape's name or an image file's path, and a slice of it
    /// after <see cref="SliceMark"/> by its identity; empty for none, and for an image nothing could
    /// find again.
    /// </summary>
    public string Key => KeyOf(_part is { } part ? part.Read()?.ToJsonString() ?? "null" : _choice.Value);

    /// <summary>The image file it draws, by its path, or the shape by its name: <see cref="Key"/> without a slice.</summary>
    public string Image => Split(Key).Image;

    /// <summary>The slice of the image it draws, by its identity; null for the whole image.</summary>
    public ulong? Slice => Split(Key).Slice;

    /// <summary>The key of a slice of an image: its path, <see cref="SliceMark"/>, the slice's identity.</summary>
    public static string KeyOf(string image, ulong slice) => $"{image}{SliceMark}{slice:x16}";

    /// <summary>A key's image, and its slice where it names one.</summary>
    public static (string Image, ulong? Slice) Split(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int mark = key.LastIndexOf(SliceMark, StringComparison.Ordinal);
        return mark > 0 && SpriteSlice.ParseId(key[(mark + SliceMark.Length)..]) is { } slice
            ? (key[..mark], slice)
            : (key, null);
    }

    /// <summary>Whether the others picked draw another.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Has it draw <paramref name="key"/> - a shape by its name, an image file by its path, none for empty - and with several picked, each of them, as one change.</summary>
    /// <param name="key">What to draw.</param>
    public void Set(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        Across<SpriteImageRow>(row => row.SetHere(key));
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<SpriteImageRow>().Any(peer => peer.Key != Key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The value the engine keeps for <paramref name="key"/>; see <see cref="Set"/>.</summary>
    internal static string ValueOf(string key)
    {
        if (key.Length == 0)
        {
            return "null";
        }

        if (key == ParticleEmitterEditor.SameAsParticles)
        {
            return ParticleEmitterEditor.SameValue;
        }

        if (Shapes.Contains(key, StringComparer.Ordinal))
        {
            return new JsonObject { ["shape"] = key }.ToJsonString();
        }

        (string image, ulong? slice) = Split(key);
        return slice is { } id
            ? new JsonObject { ["image"] = image, ["slice"] = id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture) }.ToJsonString()
            : new JsonObject { ["image"] = image }.ToJsonString();
    }

    /// <summary>What a value the engine keeps names, as <see cref="Key"/> says it.</summary>
    internal static string KeyOf(string value)
    {
        try
        {
            if (JsonNode.Parse(value) is JsonObject same && ParticleEmitterEditor.SaysSame(same))
            {
                return ParticleEmitterEditor.SameAsParticles;
            }

            if (JsonNode.Parse(value) is not JsonObject named
                || (named["shape"] ?? named["image"]) is not JsonValue key
                || !key.TryGetValue(out string? text))
            {
                return string.Empty;
            }

            return named["image"] is not null && named["slice"] is JsonValue slice && slice.TryGetValue(out string? id)
                && SpriteSlice.ParseId(id) is { } known
                    ? KeyOf(text, known)
                    : text;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private void SetHere(string key)
    {
        if (key != Key && _part is { } part)
        {
            part.WriteOn(_choice, JsonNode.Parse(ValueOf(key)), $"{Label} to {(key.Length == 0 ? "none" : key)}");
        }
        else if (key != Key)
        {
            _choice.Write(ValueOf(key), $"{_choice.What()} to {(key.Length == 0 ? "none" : key == ParticleEmitterEditor.SameAsParticles ? "the particles'" : key)}");
        }
    }
}

/// <summary>
/// The size a sprite is drawn at, in world units (its image's own, grayed, until one is typed), and a
/// way back to it.
/// </summary>
/// <remarks>
/// The engine's optional <c>SpriteSize</c>. With none, the sprite is drawn at its image's size (pixels
/// over Pixels Per Unit), shown grayed as captured. Typing a width or height sets both, the other as
/// shown, stretching the image to them or drawing it Sliced or Tiled at that size;
/// <see cref="UseImageSize"/> clears it. The engine computes Bevy's <c>custom_size</c> from it. It is
/// written as the whole size in the engine's 32-bit numbers, as an enum is, so a change is held and
/// undone as one; with several selected, each keeps its own other number.
/// </remarks>
public sealed class SpriteSizeRow : InspectorRow
{
    /// <summary>The engine's component a sprite keeps the size it is given in, which every sprite has.</summary>
    public const string Component = "SpriteSize";

    /// <summary>Where it keeps the size among its choices.</summary>
    public const string Path = "size";

    private readonly ChoiceViewModel _choice;

    internal SpriteSizeRow(ChoiceViewModel choice)
        : base("Size", Path) => _choice = choice;

    /// <summary>Whether a size is set, so the image is drawn at it rather than at its own.</summary>
    public bool Custom => Read(_choice.Value) is not null;

    /// <summary>Its width in world units: the size set, or the image's.</summary>
    public double Width => (Read(_choice.Value) ?? Natural).X;

    /// <summary>Its height in world units: the size set, or the image's.</summary>
    public double Height => (Read(_choice.Value) ?? Natural).Y;

    /// <summary>Whether the others picked are drawn at another width.</summary>
    public bool WidthMixed { get; private set; }

    /// <summary>Whether the others picked are drawn at another height.</summary>
    public bool HeightMixed { get; private set; }

    /// <summary>Whether somebody is dragging or typing one of the numbers; set by the panel.</summary>
    /// <remarks>Holds the value against the world as an enum's open list does.</remarks>
    public bool Editing
    {
        get => _choice.Editing;
        set => _choice.Editing = value;
    }

    private (double X, double Y) Natural => Inspector?.SpriteSize is { } size ? (size.X, size.Y) : (0, 0);

    /// <summary>
    /// Draws it at this width (<paramref name="axis"/> 0) or height (1), the other as shown; with
    /// several picked, each of them, each keeping its own other number, as one change. Nothing for a
    /// number below zero or not a number.
    /// </summary>
    public void Set(int axis, double value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(axis);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(axis, 1);
        if (!double.IsFinite(value) || value < 0)
        {
            return;
        }

        Across<SpriteSizeRow>(row => row.SetHere(axis, value));
    }

    /// <summary>Draws it at its image's own size again; with several picked, each of them, as one change.</summary>
    public void UseImageSize() =>
        Across<SpriteSizeRow>(row =>
        {
            if (row.Custom)
            {
                row._choice.Write("null", $"{row._choice.What()} to the image's");
            }
        });

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        SpriteSizeRow[] others = [.. peers.OfType<SpriteSizeRow>()];
        WidthMixed = others.Any(other => other.Width != Width);
        HeightMixed = others.Any(other => other.Height != Height);
    }

    /// <summary>The size a value sets, or null for none: Bevy writes a size as two numbers, and none as <c>null</c>.</summary>
    internal static (double X, double Y)? Read(string value)
    {
        try
        {
            return JsonNode.Parse(value) switch
            {
                JsonArray { Count: 2 } pair when pair[0] is JsonValue x && pair[1] is JsonValue y => (x.GetValue<double>(), y.GetValue<double>()),
                JsonObject named when named["x"] is JsonValue x && named["y"] is JsonValue y => (x.GetValue<double>(), y.GetValue<double>()),
                _ => null,
            };
        }
        catch (Exception reading) when (reading is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private void SetHere(int axis, double value)
    {
        double[] size = [Width, Height];
        if (Custom && size[axis] == value)
        {
            return;
        }

        size[axis] = value;
        var written = new JsonArray(JsonValue.Create((float)size[0]), JsonValue.Create((float)size[1]));
        _choice.Write(written.ToJsonString(), $"{_choice.What()}.{(axis == 0 ? "x" : "y")}");
    }
}

/// <summary>
/// Where a sprite turns about and is placed by: Bevy's <c>Anchor</c>, from the middle of its image,
/// half its width to each side and half its height up and down, picked from the nine edges and
/// corners or typed as numbers.
/// </summary>
/// <remarks>
/// The numbers are the field's own, so they are held, edited and undone as the generic editor's are;
/// a place picked from the list writes both as one change.
/// </remarks>
public sealed class PivotRow : InspectorRow
{
    /// <summary>The field the component keeps it in: its one, a pair of numbers.</summary>
    public const string Field = "0";

    /// <summary>What the list says for a pivot at none of its places.</summary>
    public const string Custom = "Custom";

    private readonly InspectorViewModel _inspector;
    private readonly ComponentViewModel _component;
    private readonly SpriteImageRow? _image;

    internal PivotRow(string label, InspectorViewModel inspector, ComponentViewModel component, FieldViewModel numbers, SpriteImageRow? image = null)
        : base(label, numbers.Name)
    {
        _inspector = inspector;
        _component = component;
        _image = image;
        Numbers = numbers;
    }

    /// <summary>
    /// Whether the sprite draws a slice of an image cut into them, whose own pivot it is placed by:
    /// the row then shows it, grayed, and is not changed here but in the Sprite Editor.
    /// </summary>
    public bool FromSlice => _image?.Slice is not null;

    /// <summary>
    /// The places it can be picked at, by name, as Bevy's own constants put them (bevy_sprite 0.20.1,
    /// <c>src/sprite.rs</c>, <c>Anchor::CENTER</c> and the rest): the middle, then the corners and edges,
    /// up being positive.
    /// </summary>
    public static IReadOnlyList<(string Name, double X, double Y)> Places { get; } =
    [
        ("Center", 0, 0),
        ("Top Left", -0.5, 0.5),
        ("Top", 0, 0.5),
        ("Top Right", 0.5, 0.5),
        ("Left", -0.5, 0),
        ("Right", 0.5, 0),
        ("Bottom Left", -0.5, -0.5),
        ("Bottom", 0, -0.5),
        ("Bottom Right", 0.5, -0.5),
    ];

    /// <summary>Its numbers, X and Y, which are typed and dragged as any field's are.</summary>
    public FieldViewModel Numbers { get; }

    /// <summary>The place it is at, by name, or <see cref="Custom"/>.</summary>
    public string Place
    {
        get
        {
            (double x, double y) = (Value("x"), Value("y"));
            return Places.FirstOrDefault(place => place.X == x && place.Y == y).Name ?? Custom;
        }
    }

    /// <summary>Whether the others picked are at another place.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Puts it at a place of <see cref="Places"/>; with several picked, each of them, as one change.</summary>
    /// <param name="place">The place's name.</param>
    public void Use(string place) => Across<PivotRow>(row => row.UseHere(place));

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<PivotRow>().Any(peer => peer.Place != Place);
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    private double Value(string axis) => Numbers.Values.FirstOrDefault(value => value.Label == axis)?.Value ?? 0;

    private void UseHere(string name)
    {
        if (FromSlice || Places.FirstOrDefault(place => place.Name == name) is not { Name: not null } place || Place == name)
        {
            return;
        }

        var edits = new List<ValueEdit>(2);
        foreach ((string axis, double value) in new[] { ("x", place.X), ("y", place.Y) })
        {
            if (Numbers.Values.FirstOrDefault(each => each.Label == axis) is { } held)
            {
                edits.Add(new ValueEdit(held.Offset, held.Kind, value, held.Value, $"{Numbers.Name}.{axis}"));
            }
        }

        _inspector.Edited(_component, edits, $"{_component.Name}.{Numbers.Name}");
    }
}
