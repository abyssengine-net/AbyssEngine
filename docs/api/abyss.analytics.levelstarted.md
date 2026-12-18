# LevelStarted

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player started a level: sent as `level_started`, the start of a level's funnel in a service's dashboard.

```csharp
public readonly record struct LevelStarted
```

## Constructors

### LevelStarted

```csharp
public LevelStarted(string Level)
```

The player started a level: sent as `level_started`, the start of a level's funnel in a service's dashboard.

**Parameters**

- `Level`: The level, as the game names it: `Caves 3`. The same in each of the three level events.

## Properties

### Level

```csharp
public string Level { get; init; }
```

The level, as the game names it: `Caves 3`. The same in each of the three level events.
