# EngineSystems

Class in `Abyss.Core`, from `Abyss.Core`.

The systems the engine declares itself, by the name they are registered under.

```csharp
public static class EngineSystems
```

## Constants

### ResolveTransforms

```csharp
public const string ResolveTransforms = "ResolveTransforms"
```

Recomputes every entity's [`GlobalTransform`](abyss.core.globaltransform.md) immediately, partway through your schedule.

Add it with [`Schedule.AddHosted`](abyss.core.schedule.md#addhosted) between a system that writes [`Transform`](abyss.core.transform.md) and one that reads world space, which would otherwise see last frame's values, since propagation runs in Bevy's `PostUpdate` after your schedule. A game that runs no Bevy frame, such as a dedicated server, also resolves world transforms this way. It recomputes every entity from its ancestors without change detection, so it costs the whole hierarchy each run; [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe)'s pass skips unchanged subtrees, and still runs after this.
