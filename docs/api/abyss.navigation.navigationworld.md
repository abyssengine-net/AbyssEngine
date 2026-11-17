# NavigationWorld

Class in `Abyss.Navigation`, from `Abyss.Navigation`.

A world's navmeshes; see [`NavigationWorld.Navigation3D`](abyss.navigation.navigationworld.md#navigation3d) and [`NavigationWorld.Navigation2D`](abyss.navigation.navigationworld.md#navigation2d).

```csharp
public static class NavigationWorld
```

## Methods

### Navigation3D

```csharp
public static Navigation3D Navigation3D(this World world)
```

The world's navmeshes, which the Navigation package keeps among its services.

**Parameters**

- `world`

**Exceptions**

- `InvalidOperationException`: The package's plugin is not built in this world.

### Navigation2D

```csharp
public static Navigation2D Navigation2D(this World world)
```

The world's navmeshes in 2D, which the Navigation package keeps among its services.

**Parameters**

- `world`

**Exceptions**

- `InvalidOperationException`: The package's plugin is not built in this world.
