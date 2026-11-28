# NavMeshModifier3D

Struct in `Abyss.Navigation`, from `Abyss.Navigation`.

Changes how a navmesh is baked from its entity's meshes and colliders, and from those under it: gives their floor an [`NavMeshModifier3D.Area`](abyss.navigation.navmeshmodifier3d.md#area) - a road, a pond - or leaves them out of the bake, neither floor nor wall.

```csharp
public struct NavMeshModifier3D
```

## Remarks

The nearest one counts: an entity's own, else the nearest above it that applies to its children.

## Constructors

### NavMeshModifier3D

```csharp
public NavMeshModifier3D()
```

Walkable, with those under it.

## Fields

### LeaveOut

```csharp
public bool LeaveOut
```

Whether what it changes is left out of the bake: neither floor nor wall.

### Area

```csharp
public int Area
```

The area their floor is baked as, by its place in Project Settings \> Navigation.

### ApplyToChildren

```csharp
public bool ApplyToChildren
```

Whether the entities under it are changed too.
