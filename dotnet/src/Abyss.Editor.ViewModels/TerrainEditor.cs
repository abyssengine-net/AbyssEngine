using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Terrain: its Size; its Data, the file its heights and its layers' weights are kept in;
/// its Resolution, and its heights put in from another tool's file and taken out to one
/// (<see cref="TerrainHeightsRow"/>, done through <see cref="TerrainEditing"/>); and its Layers, each a
/// surface of maps and numbers (<see cref="TerrainLayersRow"/>).
/// </summary>
public sealed class TerrainEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Terrain";

    /// <summary>Where a Terrain keeps its layers among its choices.</summary>
    public const string Layers = "layers";

    /// <inheritdoc/>
    public override string Title => "Terrain";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Numbers(Component, "size", "Size") is { } size
        && rows.Numbers(Component, "data", "Data") is { } data
        && rows.ChoiceOf(Component, Layers) is { } layers
            ? [new TerrainBrushRow(layers), size, data, new TerrainHeightsRow(data.Field), new TerrainLayersRow(layers)]
            : null;
}

/// <summary>
/// The brushes that sculpt and paint a Terrain in the Scene panel, and how the one chosen works: shown
/// from <see cref="TerrainPainting"/>, which they are the editor's, not the Terrain's.
/// </summary>
public sealed class TerrainBrushRow : InspectorRow
{
    private readonly ChoiceViewModel _layers;

    internal TerrainBrushRow(ChoiceViewModel layers)
        : base("Brush", "brush") => _layers = layers;

    /// <summary>How many layers the Terrain has, for Paint to pick among.</summary>
    public int Layers => Math.Max(1, TerrainLayersRow.Count(_layers.Value));
}

/// <summary>
/// A Terrain's Resolution and its heights to and from another tool's file, which the editor does to
/// its file (<see cref="TerrainEditing"/>), each one step of the undo.
/// </summary>
public sealed class TerrainHeightsRow : InspectorRow
{
    private readonly FieldViewModel _data;

    internal TerrainHeightsRow(FieldViewModel data)
        : base("Resolution", "resolution") => _data = data;

    /// <summary>The entity the row is for: the one its inspector shows, none outside one.</summary>
    public ulong Entity => Inspector?.Entity ?? 0;

    /// <summary>The file the Terrain names, <see cref="AssetGuid.None"/> for none, and null where those picked name others.</summary>
    public AssetGuid? File => _data.Values.Any(value => value.Mixed) ? null : _data.Referenced;
}

/// <summary>
/// A Terrain's layers, the first under the rest: each a <see cref="TerrainLayerRow"/>, added last by
/// <see cref="Add"/>, up to <see cref="MostLayers"/>, and taken away through
/// <see cref="TerrainEditing.RemoveLayer"/>, which takes its weights out of the Terrain's file with it.
/// </summary>
/// <remarks>
/// Kept by the engine as one of the Terrain's choices: <c>null</c> for none, or a list of layers, each
/// <c>{"color": image, "normal": image, "mask": image, "tint": [r, g, b, a], "tileSize": [x, z],
/// "metallic": m, "roughness": r}</c>, its tint linear and each image as a sprite's is written; a
/// value left out is a new layer's. Its rows are made again as layers come and go.
/// </remarks>
public sealed class TerrainLayersRow : InspectorRow
{
    /// <summary>The most layers a Terrain blends.</summary>
    public const int MostLayers = 8;

    private readonly ChoiceViewModel _choice;
    private TerrainLayerRow[] _layers = [];

    internal TerrainLayersRow(ChoiceViewModel choice)
        : base("Layers", choice.Path)
    {
        _choice = choice;
        Make();
    }

    /// <summary>Its layers, the first under the rest.</summary>
    public IReadOnlyList<TerrainLayerRow> Layers => _layers;

    /// <summary>Whether another layer may be added: fewer than <see cref="MostLayers"/>.</summary>
    public bool CanAdd => Count(_choice.Value) < MostLayers;

    /// <summary>Whether the others picked have another number of layers.</summary>
    public bool Mixed { get; private set; }

    /// <inheritdoc/>
    internal override IReadOnlyList<InspectorRow> Within => _layers;

    /// <summary>
    /// Adds a layer last, its maps none and its numbers the last one's - a new layer's where there is
    /// none - on every Terrain picked with room for it, as one change.
    /// </summary>
    /// <remarks>
    /// Written whole, as the engine writes it back, so what is shown is the world's at once and the
    /// next change starts from it.
    /// </remarks>
    public void Add() => Across<TerrainLayersRow>(row => row.AddHere());

    /// <inheritdoc/>
    internal override void Refresh()
    {
        if (Count(_choice.Value) != _layers.Length)
        {
            Make();
        }

        foreach (TerrainLayerRow layer in _layers)
        {
            layer.Refresh();
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        TerrainLayersRow[] same = [.. peers.OfType<TerrainLayersRow>()];
        Mixed = same.Any(peer => peer._layers.Length != _layers.Length);
        for (int at = 0; at < _layers.Length; at++)
        {
            _layers[at].Compare([.. same.Where(peer => at < peer._layers.Length).Select(peer => peer._layers[at])]);
        }
    }

    /// <summary>How many layers <paramref name="value"/> lists: none for <c>null</c>, and for what is no list.</summary>
    internal static int Count(string value)
    {
        try
        {
            return value.Length > 0 && JsonNode.Parse(value) is JsonArray listed ? listed.Count : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>Makes a row for each layer the Terrain has, in the inspector this row is in.</summary>
    private void Make()
    {
        int count = Count(_choice.Value);
        _layers = [.. Enumerable.Range(0, count).Select(index => new TerrainLayerRow(_choice, index))];
        foreach (TerrainLayerRow layer in _layers)
        {
            layer.Inspector = Inspector;
            foreach (InspectorRow row in layer.Rows)
            {
                row.Inspector = Inspector;
            }
        }
    }

    private void AddHere()
    {
        JsonArray listed;
        try
        {
            listed = _choice.Value.Length > 0 && JsonNode.Parse(_choice.Value) is JsonArray held ? held : [];
        }
        catch (JsonException)
        {
            listed = [];
        }

        if (listed.Count < MostLayers)
        {
            JsonObject added = listed.Count > 0 && listed[^1] is JsonObject last ? (JsonObject)last.DeepClone() : [];
            if (added.Count > 0)
            {
                added["color"] = null;
                added["normal"] = null;
                added["mask"] = null;
            }

            listed.Add((JsonNode)added);
            _choice.Write(listed.ToJsonString(), $"Layer {listed.Count} added to its layers");
        }
    }
}

/// <summary>
/// One of a Terrain's layers: its Color Map, Normal Map and Mask Map, its Tint, how large its textures
/// are laid on the ground, and its Metallic and Roughness where it has no mask.
/// </summary>
public sealed class TerrainLayerRow : InspectorRow
{
    internal TerrainLayerRow(ChoiceViewModel layers, int index)
        : base($"Layer {index + 1}", $"layers[{index}]")
    {
        Index = index;
        var layer = new ChoicePart(layers, [index.ToString(CultureInfo.InvariantCulture)]);
        string code = $"layers[{index}].";
        Rows =
        [
            new SpriteImageRow(layer.Within("color"), "Color Map", code + "color", "Its colors, multiplied by its Tint: drop an image here, or pick one of the project's with the button"),
            new SpriteImageRow(layer.Within("normal"), "Normal Map", code + "normal", "Which way its surface faces, as a normal map; none for the ground's own"),
            new SpriteImageRow(layer.Within("mask"), "Mask Map", code + "mask", "Its occlusion, roughness and metallic in red, green and blue; none for its Metallic and Roughness"),
            new PartColorRow("Tint", code + "tint", layer.Within("tint")),
            new PartVectorRow("Tile Size", code + "tileSize", layer.Within("tileSize"), ["X", "Z"], "%.2f") { Least = 0.01f },
            new PartNumberRow("Metallic", code + "metallic", layer.Within("metallic"), "%.2f") { Least = 0f, Most = 1f },
            new PartNumberRow("Roughness", code + "roughness", layer.Within("roughness"), "%.2f") { Least = 0f, Most = 1f },
        ];
    }

    /// <summary>Which layer it is, the first 0.</summary>
    public int Index { get; }

    /// <summary>Its rows.</summary>
    public IReadOnlyList<InspectorRow> Rows { get; }

    /// <inheritdoc/>
    internal override IReadOnlyList<InspectorRow> Within => Rows;

    /// <inheritdoc/>
    internal override void Refresh()
    {
        foreach (InspectorRow row in Rows)
        {
            row.Refresh();
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        TerrainLayerRow[] same = [.. peers.OfType<TerrainLayerRow>()];
        for (int at = 0; at < Rows.Count; at++)
        {
            Rows[at].Compare([.. same.Select(peer => peer.Rows[at])]);
        }
    }
}

/// <summary>A color inside one of a component's values, as linear red, green, blue and alpha: a Terrain layer's Tint.</summary>
public sealed class PartColorRow : InspectorRow
{
    internal PartColorRow(string label, string code, ChoicePart part)
        : base(label, code)
    {
        Part = part;
        Color = new ColorViewModel(code, Read(), Set, alpha: true, held: holding => Part.Choice.Editing = holding);
    }

    /// <summary>Where it is.</summary>
    public ChoicePart Part { get; }

    /// <summary>The color, as every color in the Inspector is edited, its picker and all.</summary>
    public ColorViewModel Color { get; }

    /// <inheritdoc/>
    internal override void Refresh() => Color.Update(Read());

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers) =>
        Color.Compare(peers.OfType<PartColorRow>().Select(peer => peer.Color));

    /// <summary>The color the value holds: white for none.</summary>
    private LinearColor Read() =>
        Part.Read() is JsonArray { Count: 4 } parts && parts.Select(ParticleNumberRow.Number).ToArray() is [var r, var g, var b, var a]
            ? new LinearColor(r, g, b, a)
            : new LinearColor(1, 1, 1, 1);

    private void Set(LinearColor color)
    {
        var written = new JsonArray((float)color.R, (float)color.G, (float)color.B, (float)color.A);
        Across<PartColorRow>(row => row.Part.WriteOn(row.Part.Choice, written.DeepClone(), Label));
    }
}

/// <summary>Numbers side by side inside one of a component's values, a list of them, each after its axis: a Terrain layer's Tile Size.</summary>
public sealed class PartVectorRow : InspectorRow
{
    internal PartVectorRow(string label, string code, ChoicePart part, IReadOnlyList<string> axes, string format)
        : base(label, code)
    {
        Part = part;
        Axes = axes;
        Format = format;
    }

    /// <summary>Where they are.</summary>
    public ChoicePart Part { get; }

    /// <summary>What each is called, in order: <c>X</c>, <c>Z</c>.</summary>
    public IReadOnlyList<string> Axes { get; }

    /// <summary>How each is written.</summary>
    public string Format { get; }

    /// <summary>The least each may be; less is written as this.</summary>
    public float Least { get; init; } = float.NegativeInfinity;

    /// <summary>Whether the value holds them.</summary>
    public bool There => Part.Read() is JsonArray parts && parts.Count == Axes.Count;

    /// <summary>The number of the axis at <paramref name="axis"/>; 0 for one not there.</summary>
    public float Value(int axis) => Part.Read() is JsonArray parts && axis >= 0 && axis < parts.Count ? ParticleNumberRow.Number(parts[axis]) : 0f;

    /// <summary>Gives the axis at <paramref name="axis"/> <paramref name="value"/>, no less than <see cref="Least"/>, on every entity picked, the others as each has them.</summary>
    public void Set(int axis, float value)
    {
        float kept = MathF.Max(value, Least);
        Across<PartVectorRow>(row =>
        {
            if (row.Part.Read() is JsonArray parts && axis >= 0 && axis < parts.Count)
            {
                var written = (JsonArray)parts.DeepClone();
                written[axis] = kept;
                row.Part.WriteOn(row.Part.Choice, written, $"{Label}.{Axes[axis]}");
            }
        });
    }
}
