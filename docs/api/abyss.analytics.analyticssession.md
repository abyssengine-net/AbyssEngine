# AnalyticsSession

Record in `Abyss.Analytics`, from `Abyss.Analytics`.

One session of play: from the game's start, or its coming back after a long time in the background, to its end.

```csharp
public record AnalyticsSession
```

## Constructors

### AnalyticsSession

```csharp
public AnalyticsSession(Guid Id, int Number, DateTimeOffset Started, Guid Player)
```

One session of play: from the game's start, or its coming back after a long time in the background, to its end.

**Parameters**

- `Id`: The session's own id.
- `Number`: Which session of the player's on this device it is, from 1.
- `Started`: When it started.
- `Player`: The player's id: random, made on this device as their consent was first given, and forgotten if they refuse it.

## Properties

### Id

```csharp
public Guid Id { get; init; }
```

The session's own id.

### Number

```csharp
public int Number { get; init; }
```

Which session of the player's on this device it is, from 1.

### Started

```csharp
public DateTimeOffset Started { get; init; }
```

When it started.

### Player

```csharp
public Guid Player { get; init; }
```

The player's id: random, made on this device as their consent was first given, and forgotten if they refuse it.
