# Physics3DPlugin

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Physics 3D as a plugin: a Jolt world for the running game, stepped on the engine's fixed clock and kept in sync with the entities. Each Rigidbody 3D becomes a body with the colliders on and under its entity that belong to no nearer body, each collider with no Rigidbody 3D at or above it becomes static ground where its GlobalTransform puts it, and bodies that ask are interpolated between steps. Code talks to bodies through [`Physics3D`](abyss.physics3d.physics3d.md), a world service.

```csharp
public sealed class Physics3DPlugin : IPlugin
```

## Remarks

It is created each time the game plays (Play in the editor, a built game starting) and its Jolt world released when it stops. Every system here writes [`Physics3DPlugin.Turn`](abyss.physics3d.physics3dplugin.md), so they run one at a time in the order added: the hierarchy and bodies, the colliders and layers, then the step, which runs alone, with the game's fixed systems after it.

A collider under a body is placed by the Transforms in between, from its own up to the body's scale, as Bevy would compute its GlobalTransform but without the body's own position and rotation: those change as the body moves, and a shape computed from them would differ in the last digits every step and be rebuilt every step.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### Started

```csharp
public void Started(World world)
```

**Parameters**

- `world`

### Stopping

```csharp
public void Stopping(World world)
```

**Parameters**

- `world`
