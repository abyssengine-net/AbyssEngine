# NetHostedLobby

Class in `Abyss.Core`, from `Abyss.Core`.

The lobby a server hosting through the engine's relay lists its game as, for players to find with [`NetLobbies`](abyss.core.netlobbies.md) ([`NetServer.Lobby`](abyss.core.netserver.md#lobby)): the game has it while it has a [`NetHostedLobby.Name`](abyss.core.nethostedlobby.md#name).

```csharp
public sealed class NetHostedLobby
```

## Remarks

The lobby is the game's online project's (Project Settings \> Services), and players of the game's own version alone see it ([`GameNetwork.Protocol`](abyss.core.gamenetwork.md#protocol)). It lives as long as the host's game on the relay: it is gone as the host stops, or the relay no longer has the game.

What the host says of its lobby - its name, whether it is listed, its properties - may be set every frame, before hosting or after: it is sent once it changes, at most once a second, and the players in it as they come and go. It is kept while the game hosts again.

## Properties

### Name

```csharp
public string Name { get; set; }
```

The lobby's name, which players see in a list: the game has a lobby while it has one, none while it is empty or blank.

**Exceptions**

- `ArgumentException`: A name longer than [`NetLobby.NameLength`](abyss.core.netlobby.md#namelength).

### Listed

```csharp
public bool Listed { get; set; }
```

Whether the lobby is in the lists players see ([`List`](abyss.core.netlobbies.md#list)); not, it is found by its code alone. Listed unless it says.

### Properties

```csharp
public IReadOnlyDictionary<string, string> Properties { get; }
```

What the lobby says of the game, by key, which players filter the lists on.

### IsOpen

```csharp
public bool IsOpen { get; private set; }
```

Whether the lobby service has the lobby now, as it last answered.

## Indexers

### this[]

```csharp
public string? this[string key] { get; set; }
```

A property of the lobby: null where it has none; set to null, it is taken away.

**Parameters**

- `key`: Its key: letters, digits, `_`, `-` and `.`, [`NetLobby.KeyLength`](abyss.core.netlobby.md#keylength) at most.

**Exceptions**

- `ArgumentException`: Such a key, or a value longer than [`NetLobby.ValueLength`](abyss.core.netlobby.md#valuelength), or one more than [`NetLobby.MostProperties`](abyss.core.netlobby.md#mostproperties).
