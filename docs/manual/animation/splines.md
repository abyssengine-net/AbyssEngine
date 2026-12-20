# Splines

A Spline is a smooth path through points called knots: a moving platform's route, an enemy's patrol, a rail or a race track. You draw it in the Scene view. A Spline Follower moves something along it with no code, a Line can draw it in the game, and your code can read where a point a distance along it is.

## Make a spline

Choose **Entity ▸ Spline ▸ Spline** for one lying on the ground in a 3D game, or **Spline 2D** for one in a 2D game. A new spline has three knots, 4 units from end to end.

The Scene view draws every spline's curve, brighter when it's selected. Splines don't show in the Game view or in a built game unless a Line draws them (see [Draw a spline in the game](#draw-a-spline-in-the-game)).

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

## Spline Follower

A Spline Follower moves its entity along a spline at an even speed while the game plays, however the knots are spaced. Add it to the entity that moves, such as a platform, an enemy or a camera, and drag the entity with the Spline onto its **Spline** slot.

| Property | Description |
| --- | --- |
| **Spline** | The entity whose Spline it follows. |
| **Speed** | Units a second along the spline. Below 0 goes back toward the first knot. |
| **Distance** | How far along the spline it is, in units from the first knot. It changes as it moves, and you can set it, tween it or key it in a clip. |
| **End** | What it does at an end: **Stop** stays there, **Loop** goes on from the other end, **Ping Pong** turns back. |
| **Face Along** | Turns it the way it goes. **Forward** points its -Z along the spline, as a model or a 3D camera looks. **Right** points its X and **Up** its Y, for a 2D sprite drawn facing that way. **None** leaves it as it is. |

The follower doesn't move while you edit. When you press Play it goes to its **Distance** along the spline and moves from there. It sets its own position, under its parent if it has one, so don't put it on the spline's own entity.

To ease it somewhere, tween its Distance:

```csharp
world.Tween(platform, Fields.SplineFollower.Distance, to: 8f, seconds: 2f, ease: Ease.InOutCubic);
```

## Draw a spline in the game

A spline itself is only drawn in the Scene view. To see it in the game, such as a rope, a rail or a track, add a [Line](../effects/line.md) to the spline's entity and tick **Along Spline**. The line follows the curve as the knots move, closed when the spline is. Its **Smoothness** sets how many points each span is drawn with.

## Splines from code

Your C# reads a spline through `world.Splines`, in world space. Distances are in world units: they stop at the ends of an open spline and go round a closed one.

```csharp
SplinePoint at = world.Splines.At(track, 4f);        // 4 units along: at.Position, at.Direction
float length = world.Splines.Length(track);
float along = world.Splines.Nearest(track, position); // how far along is the point nearest position
world.Splines.SetKnots(track, [new(a), new(b), new(c)]); // Auto knots, in the entity's space
```

The spline is measured again only when it changes, so reading it every frame costs little.

Rust systems use `GameSplines` from `abyss_ffi`, with `at`, `length`, `nearest`, `knots` and `set_knots`.

## In the Scripting API

- [WorldSplines](../../api/abyss.core.worldsplines.md)
- [SplineKnot](../../api/abyss.core.splineknot.md)

## See also

- [Tweens](tweens.md), to ease a number over time, such as a distance along a spline.
- [Line](../effects/line.md), a ribbon through a list of points or along a spline.
