namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Tilemap: its Tile Set, a slot an image cut into tiles is dropped on; how big a tile
/// is; what every tile is tinted; and its sorting layer and order among sprites. Its tiles are painted
/// in the Scene panel from the Tile Palette (<see cref="TilePainting"/>), and kept as its hidden
/// <c>tiles</c>.
/// </summary>
public sealed class TilemapEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = WorldTileSurface.Component;

    /// <summary>Where a Tilemap keeps its tile set among its choices, as a sprite keeps its image.</summary>
    public const string Tileset = "tileset";

    /// <inheritdoc/>
    public override string Title => "Tilemap";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.ChoiceOf(Component, Tileset) is { } tileset
        && rows.Numbers(Component, "tile_size", "Tile Size") is { } size
        && rows.Choice(Component, "color", "Color") is { } color
        && rows.Numbers(Component, "sorting_layer", "Sorting Layer") is { } layer
        && rows.Numbers(Component, "order_in_layer", "Order in Layer") is { } order
            ? [new SpriteImageRow(tileset, "Tile Set", "None", "The image its tiles are slices of: drop an image cut into a grid in the Sprite Editor here, or pick one of the project's images with the button", offersShapes: false), size, color, layer, order]
            : null;
}
