# NetClient

Class in `Abyss.Core`, from `Abyss.Core`.

A player's side of the game's network: its connection, what the server sent, and what to send it. From [`GameNetwork.Client`](abyss.core.gamenetwork.md#client).

```csharp
public sealed class NetClient
```

## Properties

### IsConnected

```csharp
public bool IsConnected { get; private set; }
```

Whether the server has taken this player.

### IsConnecting

```csharp
public bool IsConnecting { get; }
```

Whether it is asking a server to take it, which has not answered yet.

### Player

```csharp
public NetPlayer Player { get; private set; }
```

The server's number for this player; none until it is taken.

### JustConnected

```csharp
public bool JustConnected { get; }
```

Whether the server took this player this frame; in a fixed step, since the step before.

### JustDisconnected

```csharp
public bool JustDisconnected { get; }
```

Whether this player's connection ended this frame, in a fixed step since the step before: refused, let go, or the server gone; [`NetClient.DisconnectReason`](abyss.core.netclient.md#disconnectreason) says why.

### DisconnectReason

```csharp
public NetLeaveReason DisconnectReason { get; private set; }
```

Why this player's connection ended; [`NetLeaveReason.None`](abyss.core.netleavereason.md) while it has not.

### Stats

```csharp
public NetStats Stats { get; }
```

How this player's connection to its server is doing; all zero for a host's own player, whose messages never cross the network, or where the game plays on no server.

## Methods

### Send\<T\>

```csharp
public void Send<T>(in T message) where T : unmanaged, INetMessage
```

Sends `message` to the server, at the frame's end.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

**Parameters**

- `message`: What.

**Exceptions**

- `InvalidOperationException`: The game plays on no server.

### Received\<T\>

```csharp
public NetClientMessages<T> Received<T>() where T : unmanaged, INetMessage
```

The messages of one kind the server sent that arrived this frame; in a fixed step, since the step before; none where the game plays on no server.

**Type parameters**

- `T`: A struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).
