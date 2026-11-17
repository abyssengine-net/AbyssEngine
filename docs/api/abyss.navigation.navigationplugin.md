# NavigationPlugin

Class in `Abyss.Navigation`, from `Abyss.Navigation`.

Keeps a world's navmeshes ([`Navigation3D`](abyss.navigation.navigation3d.md), [`Navigation2D`](abyss.navigation.navigation2d.md)) as its surfaces are, while the game is edited and as it plays: a surface's bake loaded as it appears, and let go of as it goes.

```csharp
public sealed class NavigationPlugin : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
