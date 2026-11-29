# NavMeshSurface2D

Struct in `Abyss.Navigation`, from `Abyss.Navigation`.

Where agents of one type walk in a top-down 2D game: a navmesh baked from the Tilemaps under it, or from its whole scene, for the agent type it names, with the bake kept in a file beside its scene ([`NavMeshSurface2D.Baked`](abyss.navigation.navmeshsurface2d.md#baked)), which the game loads when the surface appears. Baked in the editor from Window \> Navigation \> Navigation, or by Bake in its Inspector menu.

```csharp
public struct NavMeshSurface2D
```

## Remarks

The floor is every tile painted on the Tilemaps it collects, except tiles a Tilemap Collider 2D treats as Solid, which are walls; without a Tilemap, it is the rectangle of its [`NavMeshSurface2D.Size`](abyss.navigation.navmeshsurface2d.md#size) around its entity. The colliders of collected things that stand still cut their shapes out of the floor, as Physics 2D provides them, and agents keep their radius from every edge.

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
