# Line

A Line is a ribbon through a list of points, such as a laser, a rope or a route on a map.

## Make a line

Choose **Entity ▸ Effects ▸ Line** for a 3D line, or **Line 2D** for one that draws among sprites. A new line has two points 1 unit apart along X.

## Line

Click **+** on the **Points** row to add a point, and **×** on a point to remove it. A Line keeps at least two points.

| Property | Description |
| --- | --- |
| **Along Spline** | Draws the line along the [Spline](../animation/splines.md) on the same entity, in place of its points (see [Along a spline](#along-a-spline)). |
| **Smoothness** | With **Along Spline**, how many points each span between two knots is drawn with, from 1 (straight from knot to knot) to 64. |
| **Points** | Where the line goes, in order. |
| **Loop** | Joins the last point back to the first, for a ring or a fence. |
| **World Space** | Keeps the points in world space, for points your code sets each frame. Off, they move with the entity. |
| **Width**, **Width over Line** | Width in units, times the width from the first point to the last. |
| **Color over Line** | Color from the first point to the last. |
| **Corner Vertices**, **End Cap Vertices** | Points around each corner and each end. 0 cuts corners and leaves ends flat. |
| **Alignment** | 3D only. **View** faces the camera. **Local** lies in the entity's XZ plane facing +Y. |
| **Texture Mode** | **Stretch** spans the texture once. **Tile** repeats it every **Tile Length** units. |
| **Material** | 3D only. A material file to draw with, in place of **Texture** and **Blending**. |
| **Texture**, **Blending** | The line image, and how it blends, as on a [Trail](trail.md). |
| **Flat** | Draws among sprites for a 2D camera, ordered by **Sorting Layer** and **Order in Layer**. |

**Width over Line** and **Color over Line** can be curves, gradients or random (see [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients)).

## Edit Points

1. Click **Edit Points** at the top of the Line's section.
2. Drag a point's dot in the Scene view. In 3D, click the dot and use the Move tool's handles.
3. Press Escape to stop editing.

Click the line between two points to add a point there, and Ctrl+click a dot to delete it.

## Along a spline

A line can draw a smooth curve in the game, such as a rope, a rail or a track. Add a Line to an entity with a [Spline](../animation/splines.md) and tick **Along Spline**. The line follows the spline's curve, and changes as you or your code move its knots.

Along a spline, the line is closed when the spline is, and moves with the entity. Its **Points**, **Loop** and **World Space** are hidden and not used, and there is no **Edit Points**: shape it with **Edit Spline** instead. Raise **Smoothness** if a wide line looks faceted on tight bends. With no Spline on the entity, nothing is drawn.

## Lines from code

Your C# sets and reads a Line's points through `world.Lines`. For a laser between two things, tick **World Space** and set two points each frame.

```csharp
world.Lines.SetPoints(beam, [muzzle, target]);   // every point at once
world.Lines.SetPoint(beam, 1, target);           // or one, by index
Vector3[] points = world.Lines.Points(beam);     // in entity or world space
```

Rust systems use `GameLines` from `abyss_ffi`, with `points`, `set_points` and `set_point`.

A line along a spline keeps its points but doesn't draw them. To reshape it from code, set the spline's knots with `world.Splines.SetKnots`.

## In the Scripting API

- [WorldLines](../../api/abyss.core.worldlines.md)

## See also

- [Trail](trail.md), a ribbon left behind a moving entity.
- [Particle Emitter](particle-emitter.md)
