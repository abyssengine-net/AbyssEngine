# LeaderboardFailure

Record in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

Why a leaderboard's scores could not be loaded.

```csharp
public record LeaderboardFailure
```

## Constructors

### LeaderboardFailure

```csharp
public LeaderboardFailure(LeaderboardError Error, string Message)
```

Why a leaderboard's scores could not be loaded.

**Parameters**

- `Error`: What kind of failure it was.
- `Message`: What happened, for the log rather than the player: in English, as the service said it.

## Properties

### Error

```csharp
public LeaderboardError Error { get; init; }
```

What kind of failure it was.

### Message

```csharp
public string Message { get; init; }
```

What happened, for the log rather than the player: in English, as the service said it.

### CanRetry

```csharp
public bool CanRetry { get; init; }
```

Whether loading again later can work, as the service says: by default where it couldn't be reached.

## Methods

### ToString

```csharp
public override string ToString()
```

The kind and what happened.
