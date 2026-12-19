# Splines

A Spline is a smooth path through points called knots: a moving platform's route, an enemy's patrol, a rail or a race track. You draw it in the Scene view, and your code reads where a point a distance along it is.

## Make a spline

Choose **Entity ▸ Spline ▸ Spline** for one lying on the ground in a 3D game, or **Spline 2D** for one in a 2D game. A new spline has three knots, 4 units from end to end.

The Scene view draws every spline's curve, brighter when it's selected. Splines don't show in the Game view or in a built game.

## Spline

| Property | Description |
| --- | --- |
| **Knots** | Where the spline goes, in order, in the entity's space, and how it turns at each knot (its **Mode**). Click **+** to add a knot after the last, and **×** to remove one. A spline keeps at least two. |
| **Closed** | Joins the last knot back to the first, for a loop or a race track. |

The knots move, turn and scale with the entity.

## Knot modes

| Mode | Description |
| --- | --- |
| **Auto** | Smooth through its neighbors, with no handles to set. New knots are Auto. |
| **Mirrored** | Two handles in a line, the same length. Drag either one to shape the curve. |
| **Broken** | Each handle on its own, for a sharp turn that still curves. |
| **Corner** | Straight to each neighbor. |

When you change a knot to **Mirrored** or **Broken**, its handles start where the curve already is, so it doesn't jump.

## Edit Spline

1. Click **Edit Spline** at the top of the Spline's section.
2. Drag a knot or a handle. In a 3D Scene view, click a knot or a handle, then use the Move tool's handles.
3. Press Escape to stop editing.

Click the curve to add a knot there, and Ctrl+click a knot to delete it. In a 2D Scene view the knots stay on the entity's XY plane.

## Splines from code

Your C# reads a spline through `world.Splines`, in world space. Distances are in world units: they stop at the ends of an open spline and go round a closed one.

```csharp
SplinePoint at = world.Splines.At(track, 4f);        // 4 units along: at.Position, at.Direction
float length = world.Splines.Length(track);
float along = world.Splines.Nearest(track, position); // how far along is the point nearest position
world.Splines.SetKnots(track, [new(a), new(b), new(c)]); // Auto knots, in the entity's space
```

To move something along a spline at an even speed, add to its distance each frame and set its position from `At`. The spline is measured again only when it changes, so reading it every frame costs little.

Rust systems use `GameSplines` from `abyss_ffi`, with `at`, `length`, `nearest`, `knots` and `set_knots`.

## In the Scripting API

- [WorldSplines](../../api/abyss.core.worldsplines.md)
- [SplineKnot](../../api/abyss.core.splineknot.md)

## See also

- [Tweens](tweens.md), to ease a number over time, such as a distance along a spline.
- [Line](../effects/line.md), a ribbon through a list of points.
