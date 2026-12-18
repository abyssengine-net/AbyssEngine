# LevelCompleted

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player completed a level: sent as `level_completed`.

```csharp
public readonly record struct LevelCompleted
```

## Constructors

### LevelCompleted

```csharp
public LevelCompleted(string Level, int? Score = null)
```

The player completed a level: sent as `level_completed`.

**Parameters**

- `Level`: The level, as [`LevelStarted`](abyss.analytics.levelstarted.md) named it.
- `Score`: The score it was completed with; null for none.

## Properties

### Level

```csharp
public string Level { get; init; }
```

The level, as [`LevelStarted`](abyss.analytics.levelstarted.md) named it.

### Score

```csharp
public int? Score { get; init; }
```

The score it was completed with; null for none.
