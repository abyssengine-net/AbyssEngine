# Profiler

Class in `Abyss.Core`, from `Abyss.Core`.

The Profiler's sections: parts of the game's code timed apart under names of their own, each shown in the Profiler beneath the system or section that ran it.

```csharp
public static class Profiler
```

## Remarks

```csharp
[AbyssSystem]
private static void Think(ref Brain brain, in Position position)
{
    using (Profiler.Section("Pathfinding"))
    {
        brain.Path = FindPath(position.Value, brain.Goal);
    }
}
```

## Methods

### Section

```csharp
public static ProfilerSection Section(string name)
```

Starts timing a section of the game's code, ended as what it returns is disposed: shown in the Profiler as `name`, beneath the system or section it ran in, with how many times it ran and what it allocated. Nothing is timed while the Profiler is not recording, and in a build whose profile has no Profiler a section is nothing at all.

**Parameters**

- `name`: What the Profiler calls it.
