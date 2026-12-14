# Colliders3DFitting

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A collider put on an entity in the editor fits what the entity draws - its mesh's box, or its sprite's rectangle - as it is added: a box its size, a sphere round it, a capsule along its longest side, a cylinder along the axis it is roundest about. An entity that draws nothing keeps the collider's own defaults.

```csharp
public sealed class Colliders3DFitting : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
