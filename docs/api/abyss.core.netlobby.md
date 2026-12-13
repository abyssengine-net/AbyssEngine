# NetLobby

Record in `Abyss.Core`, from `Abyss.Core`.

A game's lobby, as a list of them or a code finds it ([`NetLobbies`](abyss.core.netlobbies.md)).

```csharp
public record NetLobby
```

## Constructors

### NetLobby

```csharp
public NetLobby(string Code, string Name, int Players, int MaxPlayers, IReadOnlyDictionary<string, string> Properties)
```

A game's lobby, as a list of them or a code finds it ([`NetLobbies`](abyss.core.netlobbies.md)).

**Parameters**

- `Code`: The code its game is joined by, with [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode).
- `Name`: What its host named it.
- `Players`: How many players it has, its host's own among them.
- `MaxPlayers`: How many players it takes at most.
- `Properties`: What its host said of it, by key: a mode, a map, a region.

## Properties

### Code

```csharp
public string Code { get; init; }
```

The code its game is joined by, with [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode).

### Name

```csharp
public string Name { get; init; }
```

What its host named it.

### Players

```csharp
public int Players { get; init; }
```

How many players it has, its host's own among them.

### MaxPlayers

```csharp
public int MaxPlayers { get; init; }
```

How many players it takes at most.

### Properties

```csharp
public IReadOnlyDictionary<string, string> Properties { get; init; }
```

What its host said of it, by key: a mode, a map, a region.

### HasRoom

```csharp
public bool HasRoom { get; }
```

Whether it has room for another player.
