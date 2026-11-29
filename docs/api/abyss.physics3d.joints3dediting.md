# Joints3DEditing

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Joints in the editor: adding a joint adds a Rigidbody 3D when the entity and its ancestors have none; Edit Joint moves its anchors in the Scene view with Move tool handles; and the selection's joints are drawn there: where each holds both bodies, the line between, a hinge's axis and range, a slider's line and range, and a ragdoll joint's cone and twist.

```csharp
public sealed class Joints3DEditing : IPlugin
```

## Remarks

Edit Joint puts a point on `Anchor`, where the joint holds its own body, and one on `Connected Anchor` when that is not computed at creation, where it holds the other body (in that body's local units, or world units without one). Each moves freely with the arrows and squares of a Move handle, oriented by the Scene row's Local or Global setting and snapped like the Move tool.

Hinge and slider limits and ragdoll cones are drawn from the bodies' current placement, which is where they are when the game starts and the joint is made; a hinge's angles are measured from the direction from its axis to its entity's middle, like a door's swing.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

## Fields

### Blue

```csharp
public static readonly Vector4 Blue
```

What joints are drawn in: a light blue, \#6FB8FF, apart from the colliders' green.

## Constants

### Button

```csharp
public const string Button = "Edit Joint"
```

What the Inspector's button reads.
