# Layers

Every entity is on one of the project's 32 layers. A camera draws only the layers in its **Culling Mask**, the physics packages use layers to decide which bodies collide, and rays and overlaps can look for some layers only.

## Name the layers

1. Open **Edit ▸ Project Settings ▸ Layers**.
2. Under **Layers**, type a name in the box of a **User Layer**, from 1 to 31.

**Builtin Layer 0** is **Default**, which you can't rename and every entity starts on. A name needs a letter or a digit, up to 64 characters, and must differ from every other layer's name, ignoring case. The layers are saved in `settings/layers.json`, which the built game includes.

The same page has **Sorting Layers**, which set the order sprites are drawn in. See [Sorting layers](../2d/sprites.md#sorting-layers).

Abyss has no tags. To pick out a group of entities, give them a component of your own and narrow a system's query with `With()`, as [Filters](systems.md#filters) shows.

## Put an entity on a layer

1. Select the entity.
2. In the Inspector, pick its layer in the **Layer** row under its name (see [Layer](../editor/inspector.md#layer)).
3. If the entity has children, choose whether to change them too.

## Cameras draw some layers

A camera's **Culling Mask** starts at **Everything**. Untick a layer, and the camera draws only the ticked ones. See [Camera](../graphics/cameras.md#camera). Lights light every layer, and the Scene view draws every layer.

## Layers in code

The build generates a `Layers` class with a constant for each named layer's number. **Player Bullets** becomes `Layers.PlayerBullets`, and Default is `Layers.Default`, 0. Renaming or removing a layer is then a compile error wherever your code uses it. If `settings/layers.json` doesn't hold valid layers, the build warns (`ABYSS029`) and generates only `Layers.Default`.

A `LayerMask` is a set of the 32 layers, one bit each. Make one with `LayerMask.Of(Layers.Player, Layers.Enemy)`, `LayerMask.Everything` or `LayerMask.Nothing`. `Contains(layer)` checks a layer, `With` and `Without` add or remove one, the `|`, `&` and `~` operators combine masks, and `Bits` is the mask as a number. A `LayerMask` field in a component or in project settings shows in the Inspector as a list of layers to tick.

```csharp
world.SetLayer(bullet, Layers.PlayerBullets);
int layer = world.LayerOf(bullet);
world.SetCullingMask(minimap, LayerMask.Of(Layers.Default, Layers.Terrain));
string? name = world.Layers.NameOf(8);                      // null for a layer with no name
```

`SetLayer` and `SetCullingMask` don't change the entity's children, and a layer number outside the 32 throws. `world.CullingMaskOf`, `world.Layers.IndexOf` and `world.Layers.Named()` read them back. These calls change the entity's components right away, so make them between frames, such as in a flow (see [A game's start, flows and services](lifecycle.md)).

## Layers and physics

**Edit ▸ Project Settings ▸ Physics 2D** and **Physics 3D** each have **Collisions**, a triangle of ticks for each pair of named layers. Bodies on two layers whose tick is cleared pass through each other. In code, it's a `LayerMatrix`, with `Meet(a, b)`, `Set(a, b, meet)` and `MetBy(layer)`. Rays, swept shapes and overlaps take a `LayerMask` of the layers to find, whatever the matrix says.

See [Physics 2D bodies](../physics-2d/bodies.md#layers-and-what-collides), [Physics 2D queries](../physics-2d/queries.md#what-queries-find), [Physics 3D bodies](../physics-3d/bodies.md#layers-and-what-collides) and [Physics 3D queries](../physics-3d/queries.md#what-queries-find). A [Nav Mesh Surface 3D](../navigation/navmeshes.md#nav-mesh-surface-3d) bakes only entities on the layers in its **Layers** mask.

## In the Scripting API

- [LayerMask](../../api/abyss.core.layermask.md): some of the project's layers.
- [LayerMatrix](../../api/abyss.core.layermatrix.md): which layers meet which.
- [LayerSettings](../../api/abyss.core.layersettings.md): the project's layers by name, as `world.Layers` gives them.
- [World](../../api/abyss.core.world.md): `SetLayer`, `LayerOf`, `SetCullingMask` and `CullingMaskOf`.

## See also

- [Cameras](../graphics/cameras.md)
- [The Inspector](../editor/inspector.md)
- [Systems and schedules](systems.md)
