# NetLobbyFailure

Record in `Abyss.Core`, from `Abyss.Core`.

Why the lobbies could not be listed or found.

```csharp
public record NetLobbyFailure
```

## Constructors

### NetLobbyFailure

```csharp
public NetLobbyFailure(NetLobbyError Error, string Message)
```

Why the lobbies could not be listed or found.

**Parameters**

- `Error`: What kind of failure it was.
- `Message`: What happened, for the log rather than the player: in English.

## Properties

### Error

```csharp
public NetLobbyError Error { get; init; }
```

What kind of failure it was.

### Message

```csharp
public string Message { get; init; }
```

What happened, for the log rather than the player: in English.

### CanRetry

```csharp
public bool CanRetry { get; init; }
```

Whether asking again later can work: where the service could not be reached, was busy, or was asked too often.

## Methods

### ToString

```csharp
public override string ToString()
```

The kind and what happened.
