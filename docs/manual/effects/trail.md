# Trail

A Trail is a ribbon left behind an entity as it moves, such as a sword swing or a comet.

## Make a trail

Choose **Entity ▸ Effects ▸ Trail** for a 3D trail, or **Trail 2D** for one that draws among sprites. You can also add a Trail to any entity, such as a sprite, with **Add Component**. A new Trail tapers from its head to nothing at its tail, and fades from white to transparent.

## Trail

The ribbon runs from the entity (the head) back through the points it left (the tail). Points stay where they were left in the world.

| Property | Description |
| --- | --- |
| **Emitting** | Leaves points as the entity moves. Off, the trail lets go of the entity and fades. |
| **Time** | How long each point lasts, in seconds, which sets the trail's length. |
| **Minimum Vertex Distance** | How far the entity moves before it leaves a point, in units. |
| **Width**, **Width over Trail** | Width in units, times the width from head to tail. |
| **Color over Trail** | Color from head to tail. |
| **Corner Vertices**, **End Cap Vertices** | Points around each corner and each end. 0 cuts corners and leaves ends flat. |
| **Alignment** | 3D only. **View** faces the camera. **Local** lies in the entity's XZ plane facing +Y, for tire marks. |
| **Texture Mode** | **Stretch** spans the texture once. **Tile** repeats it every **Tile Length** units. |
| **Material** | 3D only. A material file to draw with, in place of **Texture** and **Blending**. |
| **Texture** | The trail image. The default is **Soft Streak**. |
| **Blending** | **Alpha** blends over what's behind. **Additive** adds light, so it glows. **Opaque** draws solid, cut out where the texture is under half opaque. |
| **Flat** | Draws among sprites for a 2D camera. |
| **Sorting Layer**, **Order in Layer** | Flat only. Draw order among sprites. **Order in Layer** starts at −1, so the trail draws behind the sprite it follows. |

**Width over Trail** and **Color over Trail** can be curves, gradients or random, picked once per trail (see [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients)).

Trails draw in the Scene view too, so you can drag the entity to tune the look without pressing Play.

## Trails from code

Your C# drives a Trail through `world.Trails`. Call `Clear` when the entity teleports or respawns, or the ribbon stretches across the gap.

```csharp
world.Trails.SetEmitting(ship, false);                  // lets go of the ship and fades
world.Trails.Clear(ship);                               // removes every point
world.Trails.AddPoint(ship, new Vector3(0f, 2f, 0f));   // your own point, in world space
Vector3[] points = world.Trails.Points(ship);           // oldest first, in world space
```

Rust systems use `GameTrails` from `abyss_ffi`, with `emitting`, `set_emitting`, `clear`, `add_point` and `points`.

## In the Scripting API

- [WorldTrails](../../api/abyss.core.worldtrails.md)

## See also

- [Trails of particles](particle-emitter.md#trails-of-particles), ribbons behind a Particle Emitter's particles.
- [Line](line.md), a ribbon through points you place.
