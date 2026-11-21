# 2D lights

2D lights light what a 2D camera draws. Use them for torches, spotlights, shadows and dark levels.

## How 2D lighting works

A 2D camera that sees no 2D light draws everything as its art is. Once it sees one, it draws lit:

1. Everything starts in the light of the scene's **Global Light 2D**s, added together. With none, it starts dark.
2. Each **Point Light 2D** adds light around it, up to its radius. A **Shadow Caster 2D** in the way blocks it.
3. The picture is multiplied by the light. 1 shows the art as it is, 0 is black, and 2 is twice as bright.

A camera only sees lights on layers in its **Culling Mask** (see [Layers](../scripting/layers.md)). A hidden light, or one with an Intensity of 0, lights nothing. Everything the camera draws is lit except what has [Unlit 2D](sprites.md#unlit-2d), and the game's UI. 2D lights don't light 3D cameras (see [Lights](../graphics/lights.md)).

## Make a 2D light

**Entity ▸ Light** has three 2D lights after the 3D ones:

| Item | Description |
| --- | --- |
| **Point Light 2D** | A white light shining all around, with a Radius of 4 units and hard shadows. |
| **Spot Light 2D** | The same light as a spot shining down, 90 degrees wide and at full brightness across the middle 60. |
| **Global Light 2D** | A white Global Light 2D that shows the art as it is. |

For a dark level, use one Global Light 2D with a low Intensity and a cool Color, and Point Light 2Ds for torches and windows.

## Point Light 2D

A Point Light 2D shines around its entity, or in a cone around the entity's up (+Y). Turn the entity around Z to aim a spot.

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Intensity** | Its brightness. 1 shows the art as it is, 2 twice as bright. |
| **Radius** | How far it reaches, in units. The default is 4. |
| **Inner Radius** | How far it stays at full brightness, in units, before it falls off. |
| **Falloff** | How it falls off between the two radii. 1 is even, more falls off sooner, less later. |
| **Outer Angle** | How wide it shines, in degrees. 360 is all around. |
| **Inner Angle** | How wide it shines at full brightness, in degrees. |
| **Shadows** | **None** shines through everything. **Hard**, the default, casts sharp shadows. **Soft** fades their edges as from a light **Size** units across, 0.25 by default. |

Soft shadows cost more than hard ones. Use them for a few large lights.

When a Point Light 2D is picked, the Scene panel draws its Radius and Outer Angle, with the Inner Radius and Inner Angle fainter inside. Drag the dots to change the Radius, Inner Radius and Outer Angle.

## Global Light 2D

A Global Light 2D lights everything a lit 2D camera draws, wherever it is. Several add up.

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Intensity** | Its brightness. 1 shows the art as it is, less darkens it. |

## Shadow Caster 2D

**Add Component ▸ Shadow Caster 2D** makes what its entity draws cast shadows from Point Light 2Ds whose **Shadows** are Hard or Soft.

| Property | Description |
| --- | --- |
| **Shape** | **Outline**, the default, uses the visible pixels of its sprite. **Rectangle** uses the sprite's whole rectangle, for a crate or a block. |

The caster itself is lit, and its shadow starts where the light leaves it. A light inside a caster, such as a lantern a character carries, isn't blocked by it.

On a **Tilemap**, a Shadow Caster 2D casts from the outline of its solid tiles, each counting as its [tile shape](tilemaps.md#tile-shapes). One-way tiles cast from a line along their tops, and tiles with no collision cast nothing. Put the Shadow Caster 2D on the Tilemap of walls and ground only.

## Lights in pixel art

With a [Pixel Perfect Camera](cameras-2d.md#pixel-perfect-camera), light and shadow step from art pixel to art pixel. The Scene view follows the game's first Pixel Perfect Camera.

## The Lighting switch

The lightbulb button in the Scene panel toolbar, **Lighting**, turns the Scene view's lighting on and off, including 2D lights (see [Lighting](../editor/scene-view.md#lighting)). Turn it off to work on a dark level in full light. The **Game** panel and the built game stay lit.

## How lit a point is from code

`world.Lights2D` tells how lit a point in the world is, with the same shadows the lights draw. Use it to hide a character in the dark, or to let a guard see only what's lit.

```csharp
// In a flow, or another place that runs between frames.
Vector3 light = flow.World.Lights2D.LightAt(new Vector2(4f, 1.5f));   // linear red, green and blue
float brightness = flow.World.Lights2D.BrightnessAt(new Vector2(4f, 1.5f));
bool hidden = brightness < 0.25f;
```

`LightAt` returns what multiplies the art at that point: 1 as it is, 0 dark, more than 1 brighter. `BrightnessAt` weighs the three colors as the eye does. Every light counts, on every layer. From a Rust system that takes the world, call `abyss_ffi::light_at`.

Change a light's properties as for any engine component (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)). This system makes each light with a `Flicker` component flicker:

```csharp
[AbyssComponent]
public partial struct Flicker
{
    public float Brightness;                 // the light's Intensity at rest
    [HideInInspector] public float Phase;
}

// In a plugin's Build:
World world = schedule.World;
ComponentLayout light = world.LayoutOf("PointLight2D");
ComponentField intensity = light["intensity"];
ComponentType<Flicker> flicker = world.Component<Flicker>();

schedule.Add("Flicker", [light.Write(), flicker.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<float> intensities = chunk.GetFieldView<float>(0, intensity);
        Span<Flicker> flickers = chunk.GetSpan<Flicker>(1);
        for (int row = 0; row < flickers.Length; row++)
        {
            flickers[row].Phase += context.DeltaTime * 9f;
            intensities[row] = flickers[row].Brightness * (1f + (0.1f * MathF.Sin(flickers[row].Phase)));
        }
    }
});
```

## Notes

- The camera's clear color, and a 3D camera's picture under it, are lit too.
- On a camera that doesn't draw in HDR, light makes the art at most twice as bright.
- A light inside a Tilemap's solid tiles lights only those tiles.

## In the Scripting API

- [WorldLights2D](../../api/abyss.core.worldlights2d.md) and [World.Lights2D](../../api/abyss.core.world.md#lights2d): how lit a point is.
- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [FieldView\<T\>](../../api/abyss.core.fieldview-1.md): a light's properties from C#.

## See also

- [Sprites](sprites.md)
- [Tilemaps](tilemaps.md)
- [2D cameras](cameras-2d.md)
