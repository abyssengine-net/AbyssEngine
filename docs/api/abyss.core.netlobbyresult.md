# NetLobbyResult

Record in `Abyss.Core`, from `Abyss.Core`.

What [`Find`](abyss.core.netlobbies.md#find) or [`QuickJoin`](abyss.core.netlobbies.md#quickjoin) found: the lobby, or why there is none.

```csharp
public record NetLobbyResult
```

## Constructors

### NetLobbyResult

```csharp
public NetLobbyResult(NetLobby? Lobby, NetLobbyFailure? Failure = null)
```

What [`Find`](abyss.core.netlobbies.md#find) or [`QuickJoin`](abyss.core.netlobbies.md#quickjoin) found: the lobby, or why there is none.

**Parameters**

- `Lobby`: The lobby; null where the service has none, or could not be asked.
- `Failure`: Why the service could not be asked; null where it answered, with a lobby or with none.

## Properties

### Lobby

```csharp
public NetLobby? Lobby { get; init; }
```

The lobby; null where the service has none, or could not be asked.

### Failure

```csharp
public NetLobbyFailure? Failure { get; init; }
```

Why the service could not be asked; null where it answered, with a lobby or with none.
