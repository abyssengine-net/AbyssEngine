# Line

A Line is a ribbon through a list of points, such as a laser, a rope or a route on a map.

## Make a line

- **Entity ▸ Effects ▸ Line** makes a 3D line with two points 1 unit apart along X, a fifth of a unit wide, in solid white. The Hierarchy's **+** menu has the same item.
- **Entity ▸ Effects ▸ Line 2D** makes one that draws among sprites, a tenth of a unit wide.
- **Add Component** adds one to any entity.

The Scene view shows a Line as a line segments icon.

## Line

Click **+** at the right of the **Points** row to add a point past the last one, and **×** on a point to remove it. A Line keeps at least two points.

| Property | Description |
| --- | --- |
| **Points** | Where the line goes, in order, each with an **X**, **Y** and **Z**. |
| **Loop** | Joins the last point back to the first, for a ring or a fence. |
| **World Space** | Keeps the points in world space when the entity moves, for points your code sets each frame. Off, the points move, turn and scale with the entity. |
| **Width** | Width in units, times **Width over Line**. |
| **Width over Line** | Width from the first point to the last. |
| **Color over Line** | Color from the first point to the last. |
| **Corner Vertices** | Points around each corner. 0 cuts the corner. |
| **End Cap Vertices** | Points around each end. 0 leaves the ends flat. |
| **Alignment** | 3D only. **View** faces the camera. **Local** lies in the entity's XZ plane facing +Y. |
| **Texture Mode** | **Stretch** spans the texture once from first point to last. **Tile** repeats it every **Tile Length** units. |
| **Material** | 3D only. A material file to draw with, in place of **Texture** and **Blending**. |
| **Texture** | The line image. The default is **Solid**, plain white. |
| **Blending** | **Alpha**, **Additive** or **Opaque**, as on a [Trail](trail.md). |
| **Flat** | Draws among sprites for a 2D camera. |
| **Sorting Layer**, **Order in Layer** | Flat only. Draw order among sprites. |

**Width over Line** and **Color over Line** can be a constant, a curve or gradient, or a random pick between two. See [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients).

## Edit Points

Click **Edit Points** at the top of the Line's section to place points in the Scene view.

- On a flat Line, the points are dots on the entity's XY plane. Drag a dot to move it.
- In 3D, click a dot to select it, then move it with the Move tool's handles. Snapping works as it does for entities.
- Click the line between two points to add a point there.
- Ctrl+click a dot to delete it.

Each change is one Ctrl+Z. To stop editing, press Escape, click **Edit Points** again, choose a tool or select something else.

## Lines from code

Your C# sets and reads a Line's points through `world.Lines`. For a laser between two things, tick **World Space** and set two points each frame:

```csharp
// beam is an entity with a Line whose World Space is ticked.
static void Aim(World world, ulong beam, Vector3 muzzle, Vector3 target)
{
    world.Lines.SetPoints(beam, [muzzle, target]);   // every point at once
    world.Lines.SetPoint(beam, 1, target);           // or one, by index
    Vector3[] points = world.Lines.Points(beam);     // in entity or world space
}
```

`SetPoint` throws for an index past the last point. `Points(entity, span)` reads into a span without allocating and returns the point count.

Rust systems use `GameLines` from `abyss_ffi`, with `points`, `set_points` and `set_point`.

## Notes

- A Line that doesn't change costs nothing per frame. Its mesh is rebuilt only when the Line, its points or its entity change.
- A see-through Line that crosses itself draws its later part over its earlier part.

## In the Scripting API

- [WorldLines](../../api/abyss.core.worldlines.md)

## See also

- [Trail](trail.md), a ribbon left behind a moving entity.
- [Particle Emitter](particle-emitter.md)
