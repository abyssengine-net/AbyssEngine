# NetLobbies

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's lobbies ([`GameNetwork.Lobbies`](abyss.core.gamenetwork.md#lobbies)): what a host hosting through the engine's relay lists its game as, and what players find a game to join in. A host's game has a lobby while it has a [`NetLobbies.Name`](abyss.core.netlobbies.md#name); players list the lobbies ([`ListAsync`](abyss.core.netlobbies.md#listasync)), find one by its code ([`FindAsync`](abyss.core.netlobbies.md#findasync)), or join one with room ([`QuickJoinAsync`](abyss.core.netlobbies.md#quickjoinasync)).

```csharp
public sealed class NetLobbies
```

## Remarks

A game's lobbies are its online project's (Project Settings \> Services), and its players see those of their own version alone ([`GameNetwork.Protocol`](abyss.core.gamenetwork.md#protocol)), whose games they can join. A lobby lives as long as its host's game on the relay: it is gone as the host stops, or the relay no longer has the game.

What the host says of its lobby - its name, whether it is listed, its properties - may be set every frame: it is sent once it changes, at most once a second, and the players in it as they come and go.

## Properties

### Name

```csharp
public string Name { get; set; }
```

The name of the host's lobby, which players see in a list: a lobby while it has one, none while it is empty or blank. Kept while the game hosts again.

**Exceptions**

- `ArgumentException`: A name longer than [`NetLobbies.NameLength`](abyss.core.netlobbies.md#namelength).

### Listed

```csharp
public bool Listed { get; set; }
```

Whether the host's lobby is in the lists players see ([`ListAsync`](abyss.core.netlobbies.md#listasync)); not, it is found by its code alone. Listed unless it says.

### Properties

```csharp
public IReadOnlyDictionary<string, string> Properties { get; }
```

What the host's lobby says of the game, by key, which players filter the lists on.

### IsOpen

```csharp
public bool IsOpen { get; private set; }
```

Whether the lobby service has the host's lobby now, as it last answered.

## Indexers

### this[]

```csharp
public string? this[string key] { get; set; }
```

A property of the host's lobby: null where it has none; set to null, it is taken away.

**Parameters**

- `key`: Its key: letters, digits, `_`, `-` and `.`, [`NetLobbies.KeyLength`](abyss.core.netlobbies.md#keylength) at most.

**Exceptions**

- `ArgumentException`: Such a key, or a value longer than [`NetLobbies.ValueLength`](abyss.core.netlobbies.md#valuelength), or one more than [`NetLobbies.MostProperties`](abyss.core.netlobbies.md#mostproperties).

## Methods

### ListAsync

```csharp
public Task<IReadOnlyList<NetLobby>> ListAsync(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = null)
```

The lobbies listed for this game, of its version: those with room first, the fullest first; 100 at most. Where `where` names properties, those with each of them alone.

**Parameters**

- `where`: The properties a lobby has, each with the value given; none for every lobby.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `InvalidOperationException`: The game is linked to no online project.
- `HttpRequestException`: The lobby service could not be reached, or refused.

### FindAsync

```csharp
public Task<NetLobby?> FindAsync(string code, CancellationToken cancellationToken = null)
```

The lobby of the game of `code`, listed or not; null where there is none.

**Parameters**

- `code`: The game's code, as [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode) takes it.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `ArgumentException`: No code.
- `InvalidOperationException`: The game is linked to no online project.
- `HttpRequestException`: The lobby service could not be reached, or refused.

### QuickJoinAsync

```csharp
public Task<NetLobby?> QuickJoinAsync(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = null)
```

Joins the listed lobby with room that has the most players ([`ListAsync`](abyss.core.netlobbies.md#listasync)), as [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode) does; null, joining nothing, where none has room. Awaited from the game's code, which comes back to the engine thread to join.

**Parameters**

- `where`: The properties the lobby has, each with the value given; none for any lobby.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `InvalidOperationException`: The game is linked to no online project.
- `HttpRequestException`: The lobby service could not be reached, or refused.

## Constants

### NameLength

```csharp
public const int NameLength = 64
```

The longest name a lobby has, in characters.

### MostProperties

```csharp
public const int MostProperties = 16
```

The most properties a lobby has.

### KeyLength

```csharp
public const int KeyLength = 32
```

The longest key of a property, in characters: letters, digits, `_`, `-` and `.`.

### ValueLength

```csharp
public const int ValueLength = 128
```

The longest value of a property, in characters.
