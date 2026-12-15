# ColliderCasts3DEditing

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

While the game is edited, a Jolt world of the editor's own kept in step with the entities - bodies and ground made, moved and taken away as they are, never stepped and nothing written back - so particles meet the scene's 3D colliders in the Scene panel, and a Third Person shot the editor looks through keeps out of its walls, as they will as the game plays. While it plays, the game's world is the one they meet; see `ColliderCasts3D`.

```csharp
public sealed class ColliderCasts3DEditing : IPlugin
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

As the editor builds its plugins again, for a rebuilt game, or closes it: the world let go of, and the provider with it, which the plugins built next register again.
