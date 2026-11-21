# Layers

Every entity is on one of the project's 32 layers. A camera draws only the layers in its **Culling Mask**, the physics packages use layers to decide which bodies collide, and rays and overlaps can look for some layers only.

## Name the layers

Name layers in **Edit ▸ Project Settings ▸ Layers**, under **Layers**:

- **Builtin Layer 0** is **Default**. You can't rename it, and every entity starts on it.
- **User Layer 1** to **User Layer 31** are yours. Type a name in a layer's box, and it's saved when you leave the box. A layer with no name still exists.

A name needs a letter or a digit, can be up to 64 characters, and must differ from every other layer's name, ignoring case. Beside each named layer is the name your code uses, such as `Layers.Player`.

The layers are saved in `settings/layers.json`, which the built game includes:

```json
{
  "abyssLayers": 1,
  "layers": [
    { "layer": 8, "name": "Player" },
    { "layer": 9, "name": "Player Bullets" }
  ]
}
```

The same page has **Sorting Layers**, which set the order sprites are drawn in. See [Sorting layers](../2d/sprites.md#sorting-layers).

### There are no tags

Abyss has no tags. To pick out a group of entities, give them a component of your own and narrow a system's query with `With()`, as [Filters](systems.md#filters) shows.

## Put an entity on a layer

Pick the entity's layer in the **Layer** row under its name in the Inspector (see [Layer](../editor/inspector.md#layer)). The list shows each named layer by number and name, such as **8: Player**, with **Add Layer...** at the bottom to open the Layers settings.

If the entity has children, the editor asks whether to change them too: **Yes, Change Children**, **No, This Entity Only** or **Cancel**. Either way, one Ctrl+Z undoes it.

## Cameras draw some layers

A camera's **Culling Mask** is a list of layers to tick, under **Nothing** and **Everything**. It starts at **Everything**, and once you untick a layer the camera draws only the ticked ones. See [Camera](../graphics/cameras.md#camera).

Lights light every layer, whatever the masks say. The Scene view draws every layer, so you can still select what the game's camera doesn't draw.

## Layers in code

### Layer names are constants

The build generates a `Layers` class from `settings/layers.json`, with a constant for each named layer's number. A name becomes one word with each part capitalized, so **Player Bullets** is `Layers.PlayerBullets`. A name that comes out the same as an earlier one gets a number after it. Default is `Layers.Default`, 0. Renaming or removing a layer is then a compile error wherever your code uses it.

If `settings/layers.json` doesn't hold valid layers, the build warns (`ABYSS029`) and generates only `Layers.Default`.

### Masks

A `LayerMask` is a set of the 32 layers, one bit each:

| Member | Description |
| --- | --- |
| `LayerMask.Of(Layers.Player, Layers.Enemy)` | The mask of those layers. |
| `LayerMask.Everything`, `LayerMask.Nothing` | Every layer, and none. |
| `mask.Contains(layer)` | Whether the mask has the layer. |
| `mask.With(layer)`, `mask.Without(layer)` | The mask with a layer added, or removed. |
| `a \| b`, `a & b`, `~a` | The layers in either, the layers in both, and the layers not in `a`. |
| `mask.Bits` | The mask as a number. Bit 0 is Default and bit 31 is the last layer. |

A `LayerMask` field in a component or in project settings shows in the Inspector as a list of layers to tick, like the Culling Mask.

### Reading and setting layers

```csharp
world.SetLayer(bullet, Layers.PlayerBullets);
int layer = world.LayerOf(bullet);                          // Layers.Default for an entity on none

world.SetCullingMask(minimap, LayerMask.Of(Layers.Default, Layers.Terrain));
bool seen = world.CullingMaskOf(minimap).Contains(world.LayerOf(bullet));

string? name = world.Layers.NameOf(8);                      // null for a layer with no name
int found = world.Layers.IndexOf("Player");                 // -1 for none
```

`SetLayer` and `SetCullingMask` return whether they changed anything. Neither changes the entity's children. A layer number outside the 32 throws. `world.Layers.Named()` lists the named layers, each a number and a name, with Default first.

These calls change the entity's components right away, so make them between frames, such as in a flow or a plugin hook (see [A game's start, flows and services](lifecycle.md)). In a system, they'd make its chunks stale.

## Layers and physics

The physics packages use the same layers:

- **Edit ▸ Project Settings ▸ Physics 2D** and **Physics 3D** each have **Collisions**, a triangle of ticks, one for each pair of named layers. Bodies on two layers whose tick is cleared pass through each other. In code, it's a `LayerMatrix`. `Meet(a, b)` checks a pair, `Set(a, b, meet)` changes one both ways, and `MetBy(layer)` gives the mask of layers a layer meets.
- Rays, swept shapes and overlaps take a `LayerMask` of the layers to find, whatever the Collisions matrix says. Leave it out to find every layer.

For Physics 2D, see [Layers and what collides](../physics-2d/bodies.md#layers-and-what-collides) and [What queries find](../physics-2d/queries.md#what-queries-find). For Physics 3D, see [Layers and what collides](../physics-3d/bodies.md#layers-and-what-collides) and [What queries find](../physics-3d/queries.md#what-queries-find).

A navmesh surface in the Navigation package bakes only entities on the layers in its **Layers** mask. See [Nav Mesh Surface 3D](../navigation/navmeshes.md#nav-mesh-surface-3d).

## In the Scripting API

- [LayerMask](../../api/abyss.core.layermask.md): some of the project's layers.
- [LayerMatrix](../../api/abyss.core.layermatrix.md): which layers meet which.
- [LayerSettings](../../api/abyss.core.layersettings.md): the project's layers by name, as `world.Layers` gives them.
- [World](../../api/abyss.core.world.md): `SetLayer`, `LayerOf`, `SetCullingMask` and `CullingMaskOf`.

## See also

- [Cameras](../graphics/cameras.md)
- [The Inspector](../editor/inspector.md)
- [Systems and schedules](systems.md)
