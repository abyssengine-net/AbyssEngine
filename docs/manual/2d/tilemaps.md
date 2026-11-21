# Tilemaps

A Tilemap is a grid of tiles drawn among sprites. Each tile is a slice of one image, the tile set. A level is usually several Tilemaps, such as a background, the ground and a foreground, each with its own Sorting Layer (see [Draw order](sprites.md#draw-order)) and components.

## Make a Tilemap

1. Pick the tile set image in the **Project** panel. Set **Texture Type** to **Sprite (2D and UI)** and **Sprite Mode** to **Multiple**. To make one tile one unit, set **Pixels Per Unit** to the tile size in pixels. For pixel art, set **Filter Mode** to **Point**. Click **Apply**.
2. Click **Sprite Editor**. In the **Slice** menu, choose **Grid By Cell Size** with your tile size, click **Slice**, then **Apply**. See [Sprite sheets and the Sprite Editor](sprites.md#sprite-sheets-and-the-sprite-editor).
3. Choose **Entity ▸ 2D Object ▸ Tilemap**.
4. Drop the image on the **Tile Set** slot in the **Inspector**.
5. Choose **Paint** (B) in the Scene panel toolbar, pick a tile in the **Tile Palette**, and click or drag in the **Scene** panel. The 2D view (press 2) is the easiest place to paint.

## Tilemap

| Property | Description |
| --- | --- |
| **Tile Set** | The image its tiles are slices of. |
| **Tile Size** | The cell size in units. The default, 0, uses the tile pixels over the image's Pixels Per Unit. |
| **Color** | A tint over every tile, alpha included. |
| **Sorting Layer** | The sorting layer it's drawn on. |
| **Order in Layer** | Its order on that layer. |

Cells count in whole tiles along X and up Y from the entity. Cell 0, 0 fills the square from the entity's origin to one tile along each axis. The grid moves, turns and scales with the entity.

## The Tile Palette

**Window ▸ Tile Palette** shows the tile set of the picked Tilemap. It comes forward when you choose a painting tool.

- Click a tile to make it the brush. If no painting tool, **Erase** or **Pick** is chosen, this chooses **Paint**.
- Drag over several tiles to take them as a block.
- The two buttons at the top right flip the brush across and up.
- The wheel zooms, the middle or right button pans, and F fits the tile set.

**Collision** and **Shape**, under the tile set, set how physics meets the brush's tiles and what of their cell they fill. See [Collision](#collision) and [Tile shapes](#tile-shapes). They're saved on the slices, so every Tilemap with that tile set follows.

In the palette, a dimmed tile has no collision, a band along the top marks a one-way tile, and a green outline shows a shape that doesn't fill the cell.

## Painting tools

While one entity with a Tilemap is picked, the Scene panel toolbar has six more tools:

| Tool | Key | Description |
| --- | --- | --- |
| **Select** | S | Picks cells. See [Select, move and copy tiles](#select-move-and-copy-tiles). |
| **Paint** | B | Lays the brush with its bottom left on the cell you click. Drag to paint every cell you pass. |
| **Rectangle** | U | Drag from corner to corner to fill a rectangle with the brush. |
| **Fill** | G | Fills the cell you click, and the cells joined to it that hold the same tile, with the brush's tile. |
| **Erase** | D | Removes the tiles you click or drag over. |
| **Pick** | I | Takes the tile you click, or a dragged rectangle of tiles, as the brush, then chooses Paint. |

While a painting tool is chosen, clicks paint, and the transform handles are hidden. Press W, E, R or T to go back to a transform tool. A right-click with any tool takes the tile under the pointer as the brush.

Each stroke is one step of Ctrl+Z. Escape during a stroke puts the tiles back. The painting tools don't work during Play.

### Select, move and copy tiles

With **Select** (S), drag a rectangle of cells or click one cell. Hold Shift to add cells, or Ctrl to take them away. Then, while the Scene panel has the keyboard:

| Action | Description |
| --- | --- |
| Drag | Moves the picked tiles. Escape puts them back. |
| Delete | Removes the picked tiles. On a Mac, press Cmd+Backspace. |
| Ctrl+C | Copies the picked tiles as the brush. |
| Ctrl+X | Copies the picked tiles as the brush and removes them. |
| Ctrl+V | Chooses Paint, so you paste where you click. |
| Ctrl+A | Picks every cell that holds a tile. |
| Escape | Picks no cells. |

The Tile Palette flip buttons mirror the picked tiles. **Edit ▸ Cut**, **Copy**, **Paste**, **Delete** and **Select All** also act on the tiles while Select is chosen.

## Tile shapes

A tile's shape is the part of its cell that physics and shadows use. A thin wall on one side of a cell then stops a character at the wall. Each slice has one of three shapes:

| Shape | Description |
| --- | --- |
| **Full** | The whole cell. The default. |
| **Traced** | The outline of the slice's visible pixels. **Smoothing**, in pixels, straightens it. The default, 1, turns one-pixel steps into a slope. 0 keeps every pixel corner. |
| **Drawn** | Shapes you draw on the slice. |

Set the shape with **Shape** in the Tile Palette. **Edit Shape**, the pencil button before it, opens the brush's first slice in the Sprite Editor. A flipped tile's shape flips with it, and neighboring tiles join into one outline.

### Draw a shape in the Sprite Editor

1. Switch the list at the top left of the Sprite Editor from **Slices** to **Tile Shape**.
2. Click a slice to pick it.
3. Click **Trace** to start from the outline of its art, or **Box** to start from a box around it.
4. Drag a corner to move it, or press Escape during the drag to put it back. Double-click a line to add a corner, or a corner to remove it.
5. Click **Apply**.

## Collision

How Physics 2D meets a tile is set on its slice, with **Collision** in the Tile Palette:

| Collision | Description |
| --- | --- |
| **Solid** | Ground or a wall, met from every side. The default. |
| **None** | Not met at all, such as grass or a torch. |
| **One-Way** | A platform met only from above. A character jumps up through it and lands on it. |

### Tilemap Collider 2D

**Add Component ▸ Tilemap Collider 2D**, from the Physics 2D package, makes the Tilemap collide. It needs no Rigidbody 2D.

| Property | Description |
| --- | --- |
| **Is Trigger** | Collides with nothing, and reports what crosses its outline. |
| **Material** | Its physics material. None uses the Physics 2D default. |

The collider outlines each region of solid tiles as one loop, so a long floor has no seams for a character to catch on. Each row of one-way tiles is a line along its top. The outline updates as tiles change, in play too. With the Tilemap picked, the Scene panel draws it in green.

A Platform Effector 2D on the entity sets how one-way tiles are met. See [Physics 2D bodies](../physics-2d/bodies.md). A **Shadow Caster 2D** casts shadows from the same outline. See [2D lights](lights-2d.md).

## Tilemaps from code

`world.Tilemaps` sets and reads tiles by cell. Call it from code that runs between frames, such as a flow or a plugin's `Started` hook (see [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)):

```csharp
// map: the Tilemap's entity, for example from an EntityRef field set in the Inspector.
WorldTilemaps tilemaps = flow.World.Tilemaps;

Tile grass = tilemaps.TileNamed(map, "grass");   // a slice of its tile set, by its name
Tile dirt = tilemaps.TileNamed(map, "dirt");

tilemaps.SetTile(map, 0, 0, grass);
tilemaps.SetTile(map, 1, 0, grass.Flipped(flipX: true, flipY: false));
tilemaps.SetTile(map, 2, 0, Tile.None);          // empties the cell

// Many at once write the tiles once: a level built from code.
var floor = new PlacedTile[64];
for (int x = 0; x < floor.Length; x++)
{
    floor[x] = new PlacedTile(x, -1, dirt);
}
tilemaps.SetTiles(map, floor);

Tile under = tilemaps.TileAt(map, 3, -1);
if (under.IsNone) { /* nothing there */ }

(int X, int Y) cell = tilemaps.CellAt(map, playerPosition);   // the cell a Vector3 of the world is over
int filled = tilemaps.Fill(map, cell.X, cell.Y, grass);      // like the Fill tool
```

| Method | Description |
| --- | --- |
| `SetTile`, `SetTiles` | Sets one tile, or many at once. |
| `TileAt`, `Tiles` | Returns one cell's tile, or every cell that holds a tile. |
| `Fill` | Fills like the Fill tool, and returns how many cells changed. |
| `Clear` | Removes every tile. |
| `TileNamed` | Returns a slice of the tile set by its name. |
| `CellAt` | Returns the cell under a point in the world. |
| `TileSize` | Returns the cell size in units. |
| `SetTileset`, `Tileset` | Sets or returns the tile set. |

These throw an `AbyssException` for an entity with no Tilemap.

In Rust, a system takes `GameTilemaps` from `abyss_ffi` as a parameter:

```rust
use abyss_ffi::{GameTilemaps, Tilemap};
use bevy_ecs::prelude::*;
use bevy_math::IVec2; // bevy_math = { workspace = true } in the crate's Cargo.toml

/// Empties the cell at the origin of every Tilemap whose next cell along is empty.
fn dig(mut tilemaps: GameTilemaps, maps: Query<Entity, With<Tilemap>>) {
    for map in &maps {
        if tilemaps.tile(map, IVec2::new(1, 0)).is_none() {
            tilemaps.set_tile(map, IVec2::ZERO, None);
        }
    }
}
```

`set_tile` takes `Some(abyss_ffi::Tile::of(slice))`, or `None` to empty a cell. `set_tiles` and `fill` work as in C#.

## Notes

- A tile whose slice was removed from the tile set has no collision.
- If the image isn't cut into tiles, the Tile Palette shows a **Sprite Editor** button.

## In the Scripting API

- [WorldTilemaps](../../api/abyss.core.worldtilemaps.md): a Tilemap's tiles from code.
- [Tile](../../api/abyss.core.tile.md) and [PlacedTile](../../api/abyss.core.placedtile.md): a cell's tile, and a tile with its cell.
- [TileShape](../../api/abyss.core.tileshape.md), [TileShapeKind](../../api/abyss.core.tileshapekind.md) and [TileCollision](../../api/abyss.core.tilecollision.md): a tile's shape and collision.
- [TileOutline](../../api/abyss.core.tileoutline.md): one line of a collision outline.
- [TilemapCollider2D](../../api/abyss.physics2d.tilemapcollider2d.md): the collider for a Tilemap.

## See also

- [Sprites](sprites.md)
- [2D lights](lights-2d.md)
- [Physics 2D bodies](../physics-2d/bodies.md)
