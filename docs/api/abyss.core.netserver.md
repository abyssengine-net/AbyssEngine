# NetServer

Class in `Abyss.Core`, from `Abyss.Core`.

A server's side of the game's network: its players, what they sent, and what to send them. From [`GameNetwork.Server`](abyss.core.gamenetwork.md#server).

```csharp
public sealed class NetServer
```

## Properties

### Players

```csharp
public IReadOnlyList<NetPlayer> Players { get; }
```

The players on the server now, a host's own among them, in the order they joined.

### JoinCode

```csharp
public string? JoinCode { get; }
```

The code players join this server's game by through its relay ([`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode)): six letters and digits, such as `K7Q2MX`, for the game to show. Null until the relay gives one, a moment after [`GameNetwork.Host`](abyss.core.gamenetwork.md#host) with `relay: true`, for a server that hosts through no relay, and once the relay no longer has the game ([`NetServer.RelayStatus`](abyss.core.netserver.md#relaystatus)).

### RelayStatus

```csharp
public NetRelayStatus RelayStatus { get; }
```

What the relay this server hosts through is doing for it: whether its players can join by [`NetServer.JoinCode`](abyss.core.netserver.md#joincode) yet, and if not, why.

### Lobby

```csharp
public NetHostedLobby Lobby { get; }
```

The lobby this server lists its game as, once it hosts through the engine's relay: it has one while it has a [`NetHostedLobby.Name`](abyss.core.nethostedlobby.md#name), set before hosting or after.

### Joined

```csharp
public ReadOnlySpan<NetPlayer> Joined { get; }
```

The players who joined this frame; in a fixed step, since the step before.

### Left

```csharp
public ReadOnlySpan<NetLeft> Left { get; }
```

The players who left this frame, and why; in a fixed step, since the step before.

## Methods

### AccountOf

```csharp
public ulong AccountOf(NetPlayer player)
```

The account the [`NetToken`](abyss.core.nettoken.md) `player` joined with names: the game's backend's number for them. 0 for a player of a server that takes anyone, a host's own, or one the server does not have.

**Parameters**

- `player`: Who.

### TokenDataOf

```csharp
public ReadOnlySpan<byte> TokenDataOf(NetPlayer player)
```

What the game's backend put in the [`NetToken`](abyss.core.nettoken.md) `player` joined with - a team, a match, a name - for the server to know. Empty for a player of a server that takes anyone, a host's own, or one the server does not have.

**Parameters**

- `player`: Who.

### SeenBy

```csharp
public ReadOnlySpan<NetSeen> SeenBy(NetPlayer player)
```

Where `player`'s screen showed the server's entities as they set their inputs for the step being taken: each networked entity they did not move themselves that was elsewhere then than now, and each entity under it with it, where it was in the world. What a shot is checked against, so it hits what was under the shooter's crosshair on their screen: a physics package's `AsSeenBy` asks it. Empty for a player who saw everything where it is, such as a host's own, and where the game does not serve.

**Parameters**

- `player`: Who.

**Exceptions**

- `InvalidOperationException`: Asked first in a step inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel), which may not reach the world.

A player's screen shows every copy a tenth of a second behind the server, and the server's word took a while to reach it; their inputs for a step reach the server in time for that step. So each step's inputs say which moment of the server the player's screen showed, and the server keeps where its entities were after each of its steps, no longer than [`GameNetwork.LongestRewind`](abyss.core.gamenetwork.md#longestrewind). A player's controls cross as a component marked [`NetInputAttribute`](abyss.core.netinputattribute.md): a game with none has no moment to answer by.

### StatsOf

```csharp
public NetStats StatsOf(NetPlayer player)
```

How the connection to `player` is doing; all zero for a host's own player, one the server does not have, or where the game does not serve.

**Parameters**

- `player`: Who.

### Send\<T\>

```csharp
public void Send<T>(NetPlayer player, in T message) where T : unmanaged, INetMessage
```

Sends `message` to `player`, at the frame's end.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

**Parameters**

- `player`: Who.
- `message`: What.

**Exceptions**

- `InvalidOperationException`: The game does not serve.

### SendToAll\<T\>

```csharp
public void SendToAll<T>(in T message) where T : unmanaged, INetMessage
```

Sends `message` to every player, at the frame's end.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

**Parameters**

- `message`: What.

**Exceptions**

- `InvalidOperationException`: The game does not serve.

### SendToAll\<T\>

```csharp
public void SendToAll<T>(in T message, NetPlayer except) where T : unmanaged, INetMessage
```

Sends `message` to every player but `except`, at the frame's end.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

**Parameters**

- `message`: What.
- `except`: Who not: the player who sent what it passes on, say.

**Exceptions**

- `InvalidOperationException`: The game does not serve.

### Received\<T\>

```csharp
public NetServerMessages<T> Received<T>() where T : unmanaged, INetMessage
```

The messages of one kind players sent that arrived this frame, each with who sent it; in a fixed step, since the step before; none where the game does not serve.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

### Kick

```csharp
public void Kick(NetPlayer player)
```

Lets `player` go, telling them so.

**Parameters**

- `player`: Who.

**Exceptions**

- `InvalidOperationException`: The game does not serve.

### SetOwner

```csharp
public void SetOwner(ulong entity, NetPlayer player)
```

Gives `entity`, an entity with [`Networked`](abyss.core.networked.md), to `player`, as its [`Networked.Owner`](abyss.core.networked.md#owner) says on every side: as the frame ends, or once the instance it is in is built.

**Parameters**

- `entity`: An instance's top entity, such as [`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate) returns, a networked part of one, or a networked entity placed in a scene.
- `player`: Whose it is; [`NetPlayer.None`](abyss.core.netplayer.md#none) for nobody's.

**Exceptions**

- `InvalidOperationException`: The game does not serve.
