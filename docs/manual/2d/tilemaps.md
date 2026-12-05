# Tilemaps

A Tilemap is a grid of tiles drawn among sprites. Each tile is a slice of one image, the tile set. A level is usually several Tilemaps, such as a background, the ground and a foreground, each on its own Sorting Layer (see [Draw order](sprites.md#draw-order)).

## Make a Tilemap

1. Pick the tile set image in the **Project** panel.
2. Set **Texture Type** to **Sprite (2D and UI)**, **Sprite Mode** to **Multiple**, and **Pixels Per Unit** to the tile size in pixels. Click **Apply**.
3. Click **Sprite Editor**, slice the image with **Grid By Cell Size** at your tile size, and click **Apply**. See [Sprite sheets and the Sprite Editor](sprites.md#sprite-sheets-and-the-sprite-editor).
4. Choose **Entity ▸ 2D Object ▸ Tilemap**.
5. Drop the image on the **Tile Set** slot in the **Inspector**.
6. Choose **Paint** (B) in the Scene panel toolbar.
7. Pick a tile in the **Tile Palette**, and click or drag in the **Scene** panel.

## Tilemap

| Property | Description |
| --- | --- |
| **Tile Set** | The image its tiles are slices of. |
| **Tile Size** | The cell size in units. The default, 0, uses the tile pixels over the image's Pixels Per Unit. |
| **Color** | A tint over every tile. |
| **Sorting Layer** | The sorting layer it's drawn on. |
| **Order in Layer** | Its order on that layer. |

Cells count in whole tiles along X and up Y from the entity, and the grid moves, turns and scales with it.

## The Tile Palette

**Window ▸ Tile Palette** shows the tile set of the picked Tilemap. Click a tile to make it the brush, or drag over several tiles to take them as a block. The two buttons at the top right flip the brush. **Collision** and **Shape**, under the tile set, set the brush's [collision](#collision) and [shape](#tile-shapes).

## Painting tools

While a Tilemap is picked, the Scene panel toolbar has **Select** (S), **Paint** (B), **Rectangle** (U), **Fill** (G), **Erase** (D) and **Pick** (I). **Fill** fills the cell you click and the joined cells with the same tile. **Pick** takes the tiles you click or drag over as the brush. A right-click with any tool takes the tile under the pointer. Press W, E, R or T to go back to a transform tool.

### Select, move and copy tiles

With **Select** (S), drag a rectangle of cells. Hold Shift to add cells, or Ctrl to take them away. Drag the picked tiles to move them, or press Delete to remove them. Ctrl+C copies them as the brush, and Ctrl+X also removes them. Ctrl+V chooses Paint, so you paste where you click.

## Tile shapes

A tile's shape is the part of its cell that physics and shadows use, such as a thin wall on one side of the cell. Set it on the slice with **Shape** in the Tile Palette, and every Tilemap with that tile set follows.

| Shape | Description |
| --- | --- |
| **Full** | The whole cell. The default. |
| **Traced** | The outline of the slice's visible pixels. **Smoothing**, in pixels, straightens it. |
| **Drawn** | Shapes you draw on the slice. |

A flipped tile's shape flips with it, and neighboring tiles join into one outline.

### Draw a shape in the Sprite Editor

1. Click **Edit Shape**, the pencil before **Shape** in the Tile Palette, to open the brush's first slice in the Sprite Editor.
2. Switch the list at the top left from **Slices** to **Tile Shape**.
3. Click **Trace** to start from the outline of the art, or **Box** to start from a box around it.
4. Drag the corners. Double-click a line to add a corner, or a corner to remove it.
5. Click **Apply**.

## Collision

How Physics 2D meets a tile is set on its slice, with **Collision** in the Tile Palette:

| Collision | Description |
| --- | --- |
| **Solid** | Ground or a wall, met from every side. The default. |
| **None** | Not met at all, such as grass or a torch. |
| **One-Way** | A platform met only from above. |

### Tilemap Collider 2D

**Add Component ▸ Tilemap Collider 2D**, from the Physics 2D package, makes the Tilemap collide. It needs no Rigidbody 2D.

| Property | Description |
| --- | --- |
| **Is Trigger** | Collides with nothing, and reports what crosses its outline. |
| **Material** | Its physics material. None uses the Physics 2D default. |

Its outline updates as tiles change. A Platform Effector 2D on the entity sets how one-way tiles are met (see [Platform Effector 2D](../physics-2d/bodies.md#platform-effector-2d)).

## Tilemaps from code

`world.Tilemaps` sets and reads tiles by cell. Call it from code that runs between frames, such as a flow (see [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)):

```csharp
// map: the Tilemap's entity, for example from an EntityRef field set in the Inspector.
WorldTilemaps tilemaps = flow.World.Tilemaps;
Tile grass = tilemaps.TileNamed(map, "grass");   // a slice of its tile set, by its name

tilemaps.SetTile(map, 0, 0, grass);
tilemaps.SetTile(map, 1, 0, grass.Flipped(flipX: true, flipY: false));
tilemaps.SetTile(map, 2, 0, Tile.None);          // empties the cell
```

`TileAt` returns a cell's tile, and `CellAt` the cell under a point in the world. `SetTiles` sets many tiles at once, `Fill` fills like the Fill tool, and `Clear` removes every tile. `Tiles`, `TileSize` and `Tileset` return the filled cells, the cell size and the tile set, and `SetTileset` sets it.

Reading or setting a tile takes about as long on a large map as on a small one. The first call on a Tilemap reads all its tiles, and so does the next call after something else changes them, such as an undo.

In Rust, a system takes `GameTilemaps` from `abyss_ffi` as a parameter. Its `set_tile` takes a cell as an `IVec2`, and `Some(abyss_ffi::Tile::of(slice))` or `None`.

## In the Scripting API

- [WorldTilemaps](../../api/abyss.core.worldtilemaps.md): a Tilemap's tiles from code.
- [Tile](../../api/abyss.core.tile.md) and [PlacedTile](../../api/abyss.core.placedtile.md): a cell's tile, and a tile with its cell.
- [TileShape](../../api/abyss.core.tileshape.md), [TileShapeKind](../../api/abyss.core.tileshapekind.md) and [TileCollision](../../api/abyss.core.tilecollision.md): a tile's shape and collision.
- [TilemapCollider2D](../../api/abyss.physics2d.tilemapcollider2d.md): the collider for a Tilemap.

## See also

- [Sprites](sprites.md)
- [2D lights](lights-2d.md)
- [Physics 2D bodies](../physics-2d/bodies.md)
