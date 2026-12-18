# AnalyticsRecord

Record in `Abyss.Analytics`, from `Abyss.Analytics`.

An event the game sent, as a service is given it.

```csharp
public record AnalyticsRecord
```

## Constructors

### AnalyticsRecord

```csharp
public AnalyticsRecord(string Name, IReadOnlyList<AnalyticsField> Fields, DateTimeOffset Sent, AnalyticsSession Session, IAnalyticsEvent Event)
```

An event the game sent, as a service is given it.

**Parameters**

- `Name`: What it is sent as: `level_complete`.
- `Fields`: Its fields, in the order it wrote them.
- `Sent`: When the game sent it.
- `Session`: The session it was sent in.
- `Event`: The event itself, so a service can tell one of the standard events, such as [`LevelCompleted`](abyss.analytics.levelcompleted.md), and send it as its own kind.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What it is sent as: `level_complete`.

### Fields

```csharp
public IReadOnlyList<AnalyticsField> Fields { get; init; }
```

Its fields, in the order it wrote them.

### Sent

```csharp
public DateTimeOffset Sent { get; init; }
```

When the game sent it.

### Session

```csharp
public AnalyticsSession Session { get; init; }
```

The session it was sent in.

### Event

```csharp
public IAnalyticsEvent Event { get; init; }
```

The event itself, so a service can tell one of the standard events, such as [`LevelCompleted`](abyss.analytics.levelcompleted.md), and send it as its own kind.
