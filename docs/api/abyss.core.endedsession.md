# EndedSession

Record in `Abyss.Core`, from `Abyss.Core`.

An earlier run that didn't end normally: its process crashed, froze, or was ended from outside.

```csharp
public record EndedSession
```

## Constructors

### EndedSession

```csharp
public EndedSession(string Log, string Version, DateTimeOffset Started, bool Froze)
```

An earlier run that didn't end normally: its process crashed, froze, or was ended from outside.

**Parameters**

- `Log`: The path of its log file.
- `Version`: The version it ran, as its log's first line says.
- `Started`: When it began.
- `Froze`: Whether its engine thread was frozen when it ended, in a frame that had run for 10 seconds or more.

## Properties

### Log

```csharp
public string Log { get; init; }
```

The path of its log file.

### Version

```csharp
public string Version { get; init; }
```

The version it ran, as its log's first line says.

### Started

```csharp
public DateTimeOffset Started { get; init; }
```

When it began.

### Froze

```csharp
public bool Froze { get; init; }
```

Whether its engine thread was frozen when it ended, in a frame that had run for 10 seconds or more.
