# 2D lights

2D lights light what a 2D camera draws. Use them for torches, spotlights, shadows and dark levels.

## How 2D lighting works

A 2D camera that sees no 2D light draws everything as its art is. Once it sees one, everything starts in the light of the **Global Light 2D**s, or dark if there are none. Each **Point Light 2D** adds light around it, and a **Shadow Caster 2D** in the way blocks it.

Entities with [Unlit 2D](sprites.md#unlit-2d) and the game's UI aren't lit. A camera sees only lights on layers in its **Culling Mask** (see [Layers](../scripting/layers.md)).

## Make a 2D light

**Entity ▸ Light** has **Point Light 2D**, **Spot Light 2D** and **Global Light 2D**. For a dark level, use one Global Light 2D with a low Intensity and a cool Color, and Point Light 2Ds for torches and windows. To work on a dark level in full light, turn off **Lighting** in the Scene panel toolbar (see [Lighting](../editor/scene-view.md#lighting)).

## Point Light 2D

A Point Light 2D shines around its entity, or in a cone around the entity's up (+Y). Turn the entity around Z to aim a spot.

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Intensity** | Its brightness. 1 shows the art as it is. |
| **Radius** | How far it reaches, in units. |
| **Inner Radius** | How far it stays at full brightness, in units. |
| **Falloff** | How it falls off between the two radii. 1 is even. |
| **Outer Angle** | How wide it shines, in degrees. 360 is all around. |
| **Inner Angle** | How wide it shines at full brightness, in degrees. |
| **Shadows** | **None**, **Hard** or **Soft**. Soft fades the edges as from a light **Size** units across, and costs more. |

## Global Light 2D

A Global Light 2D lights everything a lit 2D camera draws. Several add up.

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Intensity** | Its brightness. 1 shows the art as it is, less darkens it. |

## Shadow Caster 2D

A **Shadow Caster 2D** makes what its entity draws cast shadows from Point Light 2Ds whose **Shadows** are Hard or Soft. A light inside a caster, such as a lantern a character carries, isn't blocked by it.

| Property | Description |
| --- | --- |
| **Shape** | **Outline** uses the visible pixels of its sprite, and **Rectangle** its whole rectangle. |

On a **Tilemap**, it casts from the outline of the solid tiles, each by its [tile shape](tilemaps.md#tile-shapes). Put it on the Tilemap of walls and ground only.

## How lit a point is from code

`world.Lights2D` tells how lit a point in the world is, with the same shadows the lights draw. Use it to let a guard see only what's lit.

```csharp
// In a flow, or another place that runs between frames.
Vector3 light = flow.World.Lights2D.LightAt(new Vector2(4f, 1.5f));   // linear red, green and blue
float brightness = flow.World.Lights2D.BrightnessAt(new Vector2(4f, 1.5f));
bool hidden = brightness < 0.25f;
```

`LightAt` returns what multiplies the art at that point. 1 shows it as it is, 0 is dark, and more is brighter. `BrightnessAt` weighs the three colors as the eye does. From a Rust system that takes the world, call `abyss_ffi::light_at`.

To make a light flicker, write the `intensity` field of its `PointLight2D` component from a system (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)).

## In the Scripting API

- [WorldLights2D](../../api/abyss.core.worldlights2d.md) and [World.Lights2D](../../api/abyss.core.world.md#lights2d): how lit a point is.
- [ComponentLayout](../../api/abyss.core.componentlayout.md), [FieldView\<T\>](../../api/abyss.core.fieldview-1.md) and [ReadOnlyFieldView\<T\>](../../api/abyss.core.readonlyfieldview-1.md): a light's properties from C#.

## See also

- [Sprites](sprites.md)
- [Tilemaps](tilemaps.md)
- [2D cameras](cameras-2d.md)
