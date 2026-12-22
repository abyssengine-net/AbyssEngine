# Terrain

A terrain is ground made of heights on a grid, its surface blended from layers of textures: hills, valleys and fields for a 3D game. It's drawn finely near the camera and coarsely far from it, so ground several kilometers across stays fast.

## Make a terrain

Choose **Entity ▸ 3D Object ▸ Terrain**. It starts flat, 500 units across, of one grassy layer. Its entity is its middle, at its lowest ground. Move and turn the entity to move and turn the terrain.

## Terrain

| Setting | Description |
| --- | --- |
| **Brush** | The brushes that sculpt its ground and paint its layers in the Scene panel. See [Sculpt and paint](#sculpt-and-paint). |
| **Size** | How wide it is along X, how high its highest ground can stand, and how long it is along Z, in units. |
| **Data** | The `.abyterrain` file its heights and its layers' paint are kept in. None while it's flat. |
| **Resolution** | How many heights its ground has along each side, from 129 x 129 to 2049 x 2049. More holds finer shapes, in a larger file. The ground keeps its shape as it changes. |
| **Heights** | **Import...** gives it the heights in another tool's file. **Export...** writes its heights to one. |
| **Layers** | Its surfaces, up to 8, the first under the rest. **+** adds one, and the **x** on a layer takes it away with its paint. |

### Its file

A terrain's heights and paint are kept in a file of their own, so the scene stays small and its changes stay readable. The file is made the first time its ground changes, beside its scene, in a folder named after the scene, under the terrain's name: `scenes/Level1/Ground.abyterrain`. After that it's rewritten in place. Save the scene once before then, since the file goes beside it.

A change to the file is saved at once, and undone and redone like any other change. Undoing the change that made the file leaves the file where it is. A copy of a terrain shares its file until its own ground changes, when it gets a file of its own, `Ground 2.abyterrain`. The ground isn't changed while the game plays.

### Heights from other tools

**Import...** reads a 16-bit grayscale PNG, or raw 16-bit heights (`.raw`, `.r16`): little-endian, row by row, a square of them with no header. The darkest is its lowest ground, and the brightest is **Size** Y high. The first row is the terrain's -Z edge, so a picture of its heights is the terrain seen from above with -Z at the top. A file 129, 257, 513, 1025 or 2049 heights a side gives the terrain its resolution, and any other is fitted to the terrain's. **Export...** writes a PNG for a `.png` name and raw heights for any other.

## Sculpt and paint

Pick the terrain and choose a brush in its **Brush** row. Its outline follows the pointer over the ground in the Scene panel, and pressing or dragging there works the ground under it. A stroke, from the press to letting go, is one step of the undo, and **Escape** gives one up. Choose the brush again, or a transform tool, to put it away. The first stroke on a terrain makes its file.

| Brush | Description |
| --- | --- |
| **Raise** | Raises the ground, by a quarter of **Size** Y a second at full strength. Hold **Shift** to lower it. |
| **Smooth** | Evens out bumps and dips. |
| **Flatten** | Levels the ground at the height where the stroke started. |
| **Set Height** | Levels the ground at its **Height**, in units above the terrain's lowest ground. |
| **Paint** | Paints its **Layer** over the others. |

| Setting | Description |
| --- | --- |
| **Size** | How wide the brush is, in units. |
| **Strength** | How hard it works, 0 to 1. |
| **Falloff** | How much of it fades toward its edge, 0 to 1. At 0 it works its whole circle alike, and at 1 it fades all the way from its middle. |

## Layers

Each layer is a surface. Where layers overlap, they're blended by how much of each is painted there. A new terrain is all its first layer.

| Setting | Description |
| --- | --- |
| **Color Map** | Its colors, multiplied by **Tint**. None for the tint alone. |
| **Normal Map** | Which way its surface faces, as a normal map. None for the ground's own. |
| **Mask Map** | Its occlusion, roughness and metallic in red, green and blue, packed as glTF packs them, so a texture made for a model serves as it is. None for **Metallic** and **Roughness**. |
| **Tint** | What its color map is multiplied by, or its color where it has none. |
| **Tile Size** | How wide and long its textures are laid on the ground, in units. |
| **Metallic** | How metallic it is where it has no mask, 0 to 1. |
| **Roughness** | How rough it is where it has no mask, 0 to 1. |

A terrain whose layers have no mask map is drawn without reading masks at all, so masks cost nothing until a layer has one.

## Collide and navigate

To make bodies and characters stand on a terrain, add a [Terrain Collider 3D](../physics-3d/bodies.md#terrain-collider-3d) to its entity, from the Physics 3D package. A [Nav Mesh Surface 3D](../navigation/navmeshes.md#nav-mesh-surface-3d) bakes a terrain's ground when its **Geometry** is **Meshes**, and its Terrain Collider 3D when it's **Colliders**.

## Terrains from code

`world.Terrains` reads a terrain's ground at a place in the world, straight along the terrain's own Y onto its ground. A place past its edge reads its edge.

```csharp
// In the system that moves a walker at the top of the hierarchy: stand it on the
// ground, lean it with the slope, and pick a footstep by what is underfoot.
transform.TranslationY = world.Terrains.HeightAt(terrain, transform.Translation);
Vector3 up = world.Terrains.NormalAt(terrain, transform.Translation);
int surface = world.Terrains.LayerAt(terrain, transform.Translation);
```

`world.Terrains.Ground` reads its whole ground at once: its heights, its size, and a version that changes only when the ground does. Its `Triangles` are the ground as it's drawn.

A terrain's file is read once and kept, so the first read may read the file and every read after it is quick. In a game's Rust, the `GameTerrains` system parameter reads the same: `height_at`, `normal_at` and `layer_at`.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Textures](textures.md)
- [Bodies and colliders](../physics-3d/bodies.md)
- [Navmeshes](../navigation/navmeshes.md)
- Scripting API: [WorldTerrains](../../api/abyss.core.worldterrains.md), [TerrainGround](../../api/abyss.core.terrainground.md), [World](../../api/abyss.core.world.md)
