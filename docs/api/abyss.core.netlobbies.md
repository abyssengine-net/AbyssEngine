# NetLobbies

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's lobbies ([`GameNetwork.Lobbies`](abyss.core.gamenetwork.md#lobbies)), which players find a game to join in: they list the lobbies ([`List`](abyss.core.netlobbies.md#list)), find one by its code ([`Find`](abyss.core.netlobbies.md#find)), or join one with room ([`QuickJoin`](abyss.core.netlobbies.md#quickjoin)). A host lists its game as [`NetServer.Lobby`](abyss.core.netserver.md#lobby).

```csharp
public sealed class NetLobbies
```

## Remarks

A game's lobbies are its online project's (Project Settings \> Services), and its players see those of their own version alone ([`GameNetwork.Protocol`](abyss.core.gamenetwork.md#protocol)), whose games they can join. Each call answers with what it found, or with why it found nothing ([`NetLobbyFailure`](abyss.core.netlobbyfailure.md)), rather than throwing.

## Methods

### List

```csharp
public Task<NetLobbyListResult> List(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = null)
```

The lobbies listed for this game, of its version: those with room first, the fullest first; 100 at most. Where `where` names properties, those with each of them alone.

**Parameters**

- `where`: The properties a lobby has, each with the value given; none for every lobby.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `ArgumentException`: A key that is no property's ([`NetLobby.KeyLength`](abyss.core.netlobby.md#keylength)).

### Find

```csharp
public Task<NetLobbyResult> Find(string code, CancellationToken cancellationToken = null)
```

The lobby of the game of `code`, listed or not; no lobby where there is none.

**Parameters**

- `code`: The game's code, as [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode) takes it.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `ArgumentException`: No code.

### QuickJoin

```csharp
public Task<NetLobbyResult> QuickJoin(IReadOnlyDictionary<string, string>? where = null, CancellationToken cancellationToken = null)
```

Joins the listed lobby with room that has the most players ([`List`](abyss.core.netlobbies.md#list)), as [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode) does; no lobby, joining nothing, where none has room. Awaited from the game's code, which comes back to the engine thread to join.

**Parameters**

- `where`: The properties the lobby has, each with the value given; none for any lobby.
- `cancellationToken`: Ends the wait.

**Exceptions**

- `ArgumentException`: A key that is no property's ([`NetLobby.KeyLength`](abyss.core.netlobby.md#keylength)).
