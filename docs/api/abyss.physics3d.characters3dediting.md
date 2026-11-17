# Characters3DEditing

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A Character Controller 3D added in the editor brings what it moves as: a Rigidbody 3D, Kinematic, and a Capsule Collider 3D fitted to what the entity draws, in the same step of the undo; and the Inspector says under one with no capsule that it does not move as a character, and under one whose capsule lies along X or Z that it stands up.

```csharp
public sealed class Characters3DEditing : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
