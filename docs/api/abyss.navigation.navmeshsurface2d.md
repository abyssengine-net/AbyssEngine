# NavMeshSurface2D

Struct in `Abyss.Navigation`, from `Abyss.Navigation`.

Where agents of one type walk in a game seen from above, in 2D: a navmesh baked from the Tilemaps under it, or of its whole scene, for the agent type it names; the bake kept in a file beside its scene ([`NavMeshSurface2D.Baked`](abyss.navigation.navmeshsurface2d.md#baked)), which the game loads as the surface appears. Baked in the editor by Window \> Navigation \> Navigation, or by Bake on its menu in the Inspector.

```csharp
public struct NavMeshSurface2D
```

## Remarks

**The floor** is every tile painted on the Tilemaps it collects, but those a Tilemap Collider 2D meets as Solid, which are walls; where it collects no Tilemap, the rectangle of its [`NavMeshSurface2D.Size`](abyss.navigation.navmeshsurface2d.md#size) about its entity.

**Less what stands still**: the colliders of what it collects that do not move cut their shapes out of the floor, as Physics 2D gives them, and an agent keeps its radius from every edge.

## Constructors

### NavMeshSurface2D

```csharp
public NavMeshSurface2D()
```

Baked for the first agent type, from the Tilemaps under it, on every layer.

## Fields

### AgentType

```csharp
public int AgentType
```

Which agent type it is baked for: its place in Project Settings \> Navigation.

### Collect

```csharp
public NavMeshCollect2D Collect
```

Which entities.

### Layers

```csharp
public LayerMask Layers
```

Only entities on these layers are baked.

### Size

```csharp
public Vector2 Size
```

The floor's size about its entity, in the entity's units, where it collects no Tilemap.

### Baked

```csharp
public FileRef Baked
```

The navmesh it was baked as, a file beside its scene; none before it is baked.
