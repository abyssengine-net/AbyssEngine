# NavigationAgentsPlugin

Class in `Abyss.Navigation`, from `Abyss.Navigation`.

Walks a world's agents and stands its obstacles while the game plays ([`NavMeshAgent3D`](abyss.navigation.navmeshagent3d.md), [`NavMeshObstacle3D`](abyss.navigation.navmeshobstacle3d.md), and their 2D twins), never while it is edited; and lets go of them as the game stops, the navmeshes read again as they were baked, so what obstacles cut into them goes with them.

```csharp
public sealed class NavigationAgentsPlugin : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### Stopping

```csharp
public void Stopping(World world)
```

**Parameters**

- `world`
