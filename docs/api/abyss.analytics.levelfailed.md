# LevelFailed

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player failed a level: sent as `level_failed`.

```csharp
public readonly record struct LevelFailed
```

## Constructors

### LevelFailed

```csharp
public LevelFailed(string Level, int? Score = null)
```

The player failed a level: sent as `level_failed`.

**Parameters**

- `Level`: The level, as [`LevelStarted`](abyss.analytics.levelstarted.md) named it.
- `Score`: The score it was failed with; null for none.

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

The score it was failed with; null for none.
