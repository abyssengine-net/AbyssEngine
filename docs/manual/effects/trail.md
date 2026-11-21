# Trail

A Trail is a ribbon left behind an entity as it moves, such as a sword swing or a comet.

## Make a trail

- **Entity ▸ Effects ▸ Trail** makes a 3D trail, half a unit wide, with each point lasting a second. The Hierarchy's **+** menu has the same item.
- **Entity ▸ Effects ▸ Trail 2D** makes one that draws among sprites, a quarter of a unit wide, with each point lasting half a second.
- **Add Component** adds one to any entity, including a sprite.

A new Trail tapers from its head to nothing at its tail, and fades from white to transparent. The Scene view shows it as a shooting star icon.

## Trail

The ribbon runs from the entity (the head) back through the points it left (the tail). Points stay where they were left in the world, so a trail behind a wheel stays on the road.

| Property | Description |
| --- | --- |
| **Emitting** | Leaves points as the entity moves. Off, the trail lets go of the entity and fades. |
| **Time** | How long each point lasts, in seconds. This sets the trail's length. |
| **Minimum Vertex Distance** | How far the entity moves before it leaves a point, in units. Smaller is smoother and costs more. |
| **Width** | Width in units, times **Width over Trail**. |
| **Width over Trail** | Width from head to tail. |
| **Color over Trail** | Color from head to tail. |
| **Corner Vertices** | Points around each corner. 0 cuts the corner. Thick trails need more. |
| **End Cap Vertices** | Points around each end. 0 leaves the ends flat. |
| **Alignment** | 3D only. **View** faces the camera. **Local** lies in the entity's XZ plane facing +Y, for tire marks or a sword swing. |
| **Texture Mode** | **Stretch** spans the texture once from head to tail. **Tile** repeats it every **Tile Length** units. |
| **Material** | 3D only. A material file to draw with, in place of **Texture** and **Blending**. |
| **Texture** | The trail image. The default is **Soft Streak**. Drop an image on the slot, or pick one with the button. |
| **Blending** | **Alpha** blends over what's behind. **Additive** adds light, so it glows. **Opaque** draws solid, cut out where the texture is under half opaque. |
| **Flat** | Draws among sprites for a 2D camera. |
| **Sorting Layer**, **Order in Layer** | Flat only. Draw order among sprites. **Order in Layer** starts at −1, so the trail draws behind the sprite it follows. |

**Width over Trail** and **Color over Trail** can be a constant, a curve or gradient, or a random pick between two. A random pick is made once per trail. See [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients).

## While you edit

Trails draw in the Scene view too, so you can drag the entity to tune the look without pressing Play. The points aren't saved. A trail starts empty when play starts or stops, and holds still while paused.

## Trails from code

Your C# drives a Trail through `world.Trails`:

```csharp
// ship is an entity with a Trail.
static void Teleport(World world, ulong ship)
{
    world.Trails.SetEmitting(ship, false);        // lets go of the ship and fades
    bool on = world.Trails.IsEmitting(ship);

    world.Trails.Clear(ship);                     // removes every point
    world.Trails.SetEmitting(ship, true);

    world.Trails.AddPoint(ship, new Vector3(0f, 2f, 0f));   // your own point, in world space
    Vector3[] points = world.Trails.Points(ship);           // oldest first, in world space
}
```

Call `Clear` when the entity teleports or respawns, or the ribbon stretches across the gap. `Points(entity, span)` reads into a span without allocating and returns the point count.

Rust systems use `GameTrails` from `abyss_ffi`, with `emitting`, `set_emitting`, `clear`, `add_point` and `points`.

## Notes

- A see-through trail that crosses itself draws its newer part over its older part.

## In the Scripting API

- [WorldTrails](../../api/abyss.core.worldtrails.md)

## See also

- [Trails of particles](particle-emitter.md#trails-of-particles), ribbons behind a Particle Emitter's particles.
- [Line](line.md), a ribbon through points you place.
