# NavMeshGeometry3D

Enum in `Abyss.Navigation`, from `Abyss.Navigation`.

What a [`NavMeshSurface3D`](abyss.navigation.navmeshsurface3d.md) is baked from.

```csharp
public enum NavMeshGeometry3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Meshes` | 0 | What is drawn: every mesh, and every Terrain's ground, as finely as the navmesh is sampled. |
| `Colliders` | 1 | The colliders that do not move, as a physics package has them. |
| `Both` | 2 | Both. |
