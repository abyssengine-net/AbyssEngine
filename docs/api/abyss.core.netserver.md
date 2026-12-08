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

### Joined

```csharp
public ReadOnlySpan<NetPlayer> Joined { get; }
```

The players who joined this frame.

### Left

```csharp
public ReadOnlySpan<NetLeft> Left { get; }
```

The players who left this frame, and why.

## Methods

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
public ServerMessages<T> Received<T>() where T : unmanaged, INetMessage
```

The messages of one kind players sent that arrived this frame, each with who sent it; none where the game does not serve.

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
