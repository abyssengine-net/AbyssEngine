# Joints2DEditing

Class in `Abyss.Physics2D`, from `Abyss.Physics2D`.

Joints in the editor: adding a joint adds a Rigidbody 2D when the entity and its ancestors have none; Edit Joint drags its anchors in the Scene view; and the selection's joints are drawn there: where each holds both bodies, the line between, and the direction of a slider and a wheel's suspension.

```csharp
public sealed class Joints2DEditing : IPlugin
```

## Remarks

Edit Joint puts a dot on `Anchor`, where the joint holds its own body, and one on `Connected Anchor` when that is not computed at creation, where it holds the other body (in that body's local units, or world units without one), each in the entity's local units, placed by its GlobalTransform. A computed connected anchor is drawn at the anchor, where the joint will put it.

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
