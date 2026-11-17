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

Recomputes every entity's [`GlobalTransform`](abyss.core.globaltransform.md) **now**, part way through your schedule.

Add it with [`Schedule.AddHosted`](abyss.core.schedule.md#addhosted) between a system writing [`Transform`](abyss.core.transform.md) and one reading world space, which otherwise sees last frame's values, as propagation runs in Bevy's `PostUpdate` after your schedule. Also how a game that runs no Bevy frame, a dedicated server, resolves world transforms.

**The thorough form, not the cheap one:** it recomputes every entity from its ancestors with no change detection, costing the whole hierarchy each run. [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe)'s pass skips subtrees nothing moved, and still runs after this.
