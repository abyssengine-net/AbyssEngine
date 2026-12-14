# Colliders3DEditing

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

The sized 3D colliders, edited in the Scene view with Edit Collider: a box has a dot in the middle of each face, which moves that face while the opposite one stays; a sphere one at each end of its three axes, which set its radius; and a capsule or a cylinder four around its middle, which set its radius, and one at each end, which set its height. A mesh collider is its mesh, and has none.

```csharp
public sealed class Colliders3DEditing : IPlugin
```

## Remarks

Each dot slides only along its own line (out of its face, along its radius) and snaps to the Move tool's step along it with Ctrl or the magnet. As with the Rect tool, Alt drags about the middle, moving the opposite side too, and Shift keeps the proportions, growing the other sizes about their middles. Dots are in the entity's local units, placed by its Transform, so a scaled or rotated entity's dots sit on its collider as drawn.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

## Constants

### Button

```csharp
public const string Button = "Edit Collider"
```

What the Inspector's button reads.
