# GameNetwork

Class in `Abyss.Core`, from `Abyss.Core`.

The game's network: a server, a player of one, or both at once (a host, who plays on its own server); from [`World.Network`](abyss.core.world.md#network).

```csharp
public sealed class GameNetwork
```

## Remarks

Start it with [`GameNetwork.Host`](abyss.core.gamenetwork.md#host), [`GameNetwork.Serve`](abyss.core.gamenetwork.md#serve) or [`GameNetwork.Join`](abyss.core.gamenetwork.md#join), from a menu's button or a plugin; it stops with [`GameNetwork.Stop`](abyss.core.gamenetwork.md#stop), and as the game ends. Then each frame, before the game's systems and its fixed steps, it reads what arrived, and after them it sends what they sent: [`GameNetwork.Server`](abyss.core.gamenetwork.md#server) is the server's side, and [`GameNetwork.Client`](abyss.core.gamenetwork.md#client) a player's. A host has both, and what its own player and its server send each other never crosses the network.

The frame's systems and the fixed systems ([`Schedule.Fixed`](abyss.core.schedule.md#fixed)) each read what arrived once: a frame's systems in the frame it arrived, as it is gone the frame after, and the fixed systems in the first step after it arrived, though a frame may take no step or several. Who joined and left, and whether this player just connected, are read the same way. A player of another version of the game - another Product, Version or engine - is refused.

## Properties

### Server

```csharp
public NetServer Server { get; }
```

The server's side: its players, and what they sent. Only while it serves ([`GameNetwork.IsServer`](abyss.core.gamenetwork.md#isserver)).

### Client

```csharp
public NetClient Client { get; }
```

A player's side: its connection, and what the server sent. Only while it plays ([`GameNetwork.IsClient`](abyss.core.gamenetwork.md#isclient)).

### IsServer

```csharp
public bool IsServer { get; }
```

Whether it serves: with [`GameNetwork.Serve`](abyss.core.gamenetwork.md#serve), or as a host.

### IsClient

```csharp
public bool IsClient { get; }
```

Whether it plays: on a server elsewhere with [`GameNetwork.Join`](abyss.core.gamenetwork.md#join), or as a host.

### IsHost

```csharp
public bool IsHost { get; }
```

Whether it serves and plays at once: started with [`GameNetwork.Host`](abyss.core.gamenetwork.md#host).

### IsActive

```csharp
public bool IsActive { get; }
```

Whether it is doing anything.

### Port

```csharp
public int Port { get; private set; }
```

The port it serves on: the one the system picked where it was asked for port 0; 0 when it does not serve.

### Protocol

```csharp
public ulong Protocol { get; }
```

The number a player and its server agree on to play together, made of the game's Product, its Version and the engine's version: a player whose number differs is refused.

## Methods

### Host

```csharp
public void Host(int port = 7777, int maxPlayers = 8)
```

Serves on `port` and plays on it too: a host, its own player one of `maxPlayers`. What it did before is stopped first.

**Parameters**

- `port`: The port, on every network of this machine: [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) unless it says; 0 for one the system picks.
- `maxPlayers`: How many players at most, its own among them.

**Exceptions**

- `ArgumentOutOfRangeException`: A port outside 0 to 65535, or no room for a player.
- `AbyssException`: `AbyssStatus.Network` where the port is another program's.

### Serve

```csharp
public void Serve(int port = 7777, int maxPlayers = 8)
```

Serves on `port` for `maxPlayers`, playing none of its own: a dedicated server. What it did before is stopped first.

**Parameters**

- `port`: The port, on every network of this machine: [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) unless it says; 0 for one the system picks.
- `maxPlayers`: How many players at most.

**Exceptions**

- `ArgumentOutOfRangeException`: A port outside 0 to 65535, or no room for a player.
- `AbyssException`: `AbyssStatus.Network` where the port is another program's.

### Join

```csharp
public void Join(string address)
```

Joins the server at `address` as a player: [`NetClient.IsConnected`](abyss.core.netclient.md#isconnected) once it takes the player, [`NetClient.JustDisconnected`](abyss.core.netclient.md#justdisconnected) where it refuses. What it did before is stopped first.

**Parameters**

- `address`: A machine and a port - `192.168.1.20:7777`, `play.example.com` - [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) where it names none.

**Exceptions**

- `ArgumentException`: No address.
- `AbyssException`: `AbyssStatus.Network` where it names no machine.

### Stop

```csharp
public void Stop()
```

Stops serving or playing, telling the other side; nothing where it is doing neither.

## Constants

### DefaultPort

```csharp
public const int DefaultPort = 7777
```

The port a game serves on, and joins at, where it says none.
