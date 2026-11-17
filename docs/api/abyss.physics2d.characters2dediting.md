# Characters2DEditing

Class in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A Character Controller 2D put on an entity in the editor brings what it moves with: a Rigidbody 2D, Kinematic and never turned, and a Capsule Collider 2D fitted to what the entity draws, each where the entity has none, all in the one step of the undo that put the controller on.

```csharp
public sealed class Characters2DEditing : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
