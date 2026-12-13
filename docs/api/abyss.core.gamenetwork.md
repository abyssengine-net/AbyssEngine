# GameNetwork

Class in `Abyss.Core`, from `Abyss.Core`.

The game's network: a server, a player of one, or both at once (a host, who plays on its own server); from [`World.Network`](abyss.core.world.md#network).

```csharp
public sealed class GameNetwork
```

## Remarks

Start it with [`GameNetwork.Host`](abyss.core.gamenetwork.md#host), [`GameNetwork.Serve`](abyss.core.gamenetwork.md#serve) or [`GameNetwork.Join`](abyss.core.gamenetwork.md#join), from a menu's button or a plugin; it stops with [`GameNetwork.Stop`](abyss.core.gamenetwork.md#stop), and as the game ends. Then each frame, before the game's systems and its fixed steps, it reads what arrived, and after them it sends what they sent: [`GameNetwork.Server`](abyss.core.gamenetwork.md#server) is the server's side, and [`GameNetwork.Client`](abyss.core.gamenetwork.md#client) a player's. A host has both, and what its own player and its server send each other never crosses the network.

The frame's systems and the fixed systems ([`Schedule.Fixed`](abyss.core.schedule.md#fixed)) each read what arrived once: a frame's systems in the frame it arrived, as it is gone the frame after, and the fixed systems in the first step after it arrived, though a frame may take no step or several. Who joined and left, and whether this player just connected, are read the same way. A player of another version of the game - another Product, Version or engine - is refused.

A server takes players over UDP, and over WebSockets on the TCP port of the same number, as a game in a browser has no UDP: desktop, mobile and browser players play together. A game in a browser, which cannot listen, always hosts and serves through the relay alone.

A host on a network at home is reached only by players on the same network, or after its router forwards the port. Hosted with `relay: true`, it is reached from anywhere through the engine's relay too, which gives it a code ([`NetServer.JoinCode`](abyss.core.netserver.md#joincode)) its players join by with [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode).

Everything that crosses is encrypted, and a packet changed on the way or sent again by someone else is dropped. A server started with no key takes anyone who plays the same version: a game on a network at home, or among friends. One given a [`NetKey`](abyss.core.netkey.md) takes only players with a [`NetToken`](abyss.core.nettoken.md) made with it, which the game's backend makes for each player it lets in.

## Properties

### IsReplaying

```csharp
public bool IsReplaying { get; private set; }
```

Whether the predicted fixed systems are running again over steps already taken, as a player puts the copies it predicts where the server has them ([`NetMovement.Predicted`](abyss.core.netmovement.md)): what a sound, an effect or an instance of this player's alone checks, as each belongs in a step's first run alone. A networked instance spawned with [`GameNetwork.Spawn`](abyss.core.gamenetwork.md#spawn) needs no check: a step run again spawns it again in place.

While it is true, [`GameTime.FixedSteps`](abyss.core.gametime.md#fixedsteps) and [`GameTime.ElapsedTime`](abyss.core.gametime.md#elapsedtime) are the step's run again, and only the systems marked [`AbyssSystemAttribute.Predicted`](abyss.core.abysssystemattribute.md#predicted) run, over the copies the player predicts, each with the input it had in that step.

### LongestRewind

```csharp
public float LongestRewind { get; set; }
```

How far back, in seconds, a server checks where a player saw its entities ([`NetServer.SeenBy`](abyss.core.netserver.md#seenby)): a player whose screen was further behind is checked as if it were that far, and leads their aim by the rest. 0.6 by default, which a round trip of about 450 milliseconds reaches, with the tenth of a second every copy is shown behind its server. Kept across hosting, serving and joining.

**Exceptions**

- `ArgumentOutOfRangeException`: A value outside 0 to 2 seconds.

Further back, a player with a slow connection hits a target that has been behind a wall on its own screen for longer. At 0 the server keeps nothing of where its entities were, for a game whose server never asks.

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

### Lobbies

```csharp
public NetLobbies Lobbies { get; }
```

The engine's lobbies: what a host hosting through the engine's relay lists its game as, and what players find a game to join in; see [`NetLobbies`](abyss.core.netlobbies.md).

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

The port it serves on: the one the system picked where it was asked for port 0; 0 when it does not serve, or serves through a relay alone.

### Protocol

```csharp
public ulong Protocol { get; }
```

The number a player and its server agree on to play together, made of the game's Product, its Version and the engine's version: a player whose number differs is refused.

### SimulatedPing

```csharp
public float SimulatedPing { get; private set; }
```

The time a worse network made on purpose adds to a round trip, in seconds; 0 for the network as it is. See [`GameNetwork.Simulate`](abyss.core.gamenetwork.md#simulate).

### SimulatedLoss

```csharp
public float SimulatedLoss { get; private set; }
```

The share of what this copy sends that a worse network made on purpose loses, 0 to 1. See [`GameNetwork.Simulate`](abyss.core.gamenetwork.md#simulate).

## Methods

### SetInput\<T\>

```csharp
public void SetInput<T>(in T input) where T : unmanaged, INetInput
```

Sets this player's `T` for the fixed step beginning: from an input system, which runs at the start of each step before the other fixed systems. Set again in the same step, the last one stands; not set, it reads zero.

**Type parameters**

- `T`

**Parameters**

- `input`

**Exceptions**

- `InvalidOperationException`: Not called from an input system, or `T` is not registered.

As the input systems end, the engine writes it into `T` on every entity this player controls, and a player's game sends it to its server, which writes it into the same entities there at its step of the same number; see [`NetInputAttribute`](abyss.core.netinputattribute.md). A server with no player of its own ([`GameNetwork.Serve`](abyss.core.gamenetwork.md#serve)) has nothing to set, and nothing is.

### MovesHere

```csharp
public bool MovesHere(in Networked networked)
```

Whether this copy of the game moves an entity marked `networked` itself, rather than showing it where another copy puts it: every entity in a game of one; on a server, all but those a player moves ([`NetMovement.Owner`](abyss.core.netmovement.md)) other than its own player; on a player, its own that it moves or predicts ([`NetMovement.Predicted`](abyss.core.netmovement.md)).

**Parameters**

- `networked`: The entity's [`Networked`](abyss.core.networked.md).

What a system that steps entities checks, such as physics: one moved elsewhere is where its Transform puts it.

### Spawn

```csharp
public ulong Spawn(PrefabId prefab, Vector3 position, Quaternion rotation, NetPlayer owner)
```

Spawns an instance of `prefab`, a prefab whose top is [`Networked`](abyss.core.networked.md), for `owner`, from a system marked [`AbyssSystemAttribute.Predicted`](abyss.core.abysssystemattribute.md#predicted): built at once in the owner's game too, rather than a round trip later as the server's copy comes, and made that copy as it does. A thrown ball, a rocket, a mine put down.

**Parameters**

- `prefab`: The prefab, loaded, its top [`Networked`](abyss.core.networked.md).
- `position`: Where its top goes.
- `rotation`: How its top is turned.
- `owner`: Whose it is: the player whose input spawned it.

**Returns** Its top entity, as [`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate) returns one; 0 where this copy of the game builds none: another player's.

**Exceptions**

- `InvalidOperationException`: Not called from a predicted system, or the system did not declare [`StructuralAccess.AndInstantiate`](abyss.core.structuralaccess.md#andinstantiate).

Call it as [`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate) is called, in the same predicted system on every side, for the player whose input it answers: `context.Network.Spawn(ball, at, Quaternion.Identity, networked.Owner)`. It is built when the system's commands apply, at its place among them, so what the system records after it finds it.

A server builds it, theirs at once, and marks it with the step and how many of the prefab they spawned in it before. The owner's game builds it too, a stand-in it predicts as its own copies ([`NetMovement.Predicted`](abyss.core.netmovement.md)), until the server's copy comes with the same mark: then the stand-in is that copy, the same entity, put right where the two differ. A stand-in the server's state of its step comes without goes, as the server never made it. A step run again ([`GameNetwork.IsReplaying`](abyss.core.gamenetwork.md#isreplaying)) builds nothing new: its spawn places the stand-in it built before where it now says, and one it no longer spawns goes as the replay ends. Another player's game builds nothing, and has the server's copy as it comes; a game of one builds it as [`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate) does.

The prefab is to be loaded before: one still loading is built once loaded, later than the server's. A value a predicted system changes in the instance is to be [`ReplicatedAttribute`](abyss.core.replicatedattribute.md), as for any copy predicted: what a step run again starts from is what crosses.

### Host

```csharp
public void Host(int port = 7777, int maxPlayers = 8, NetKey? key = null, bool relay = false)
```

Serves on `port` and plays on it too: a host, its own player one of `maxPlayers`. What it did before is stopped first.

**Parameters**

- `port`: The port, on every network of this machine: [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) unless it says; 0 for one the system picks.
- `maxPlayers`: How many players at most, its own among them.
- `key`: Where it names one, only players with a [`NetToken`](abyss.core.nettoken.md) made with it join; with none, anyone who plays the same version does.
- `relay`: Whether it hosts through the engine's relay too, for players who cannot reach this machine: a moment later the relay gives it a [`NetServer.JoinCode`](abyss.core.netserver.md#joincode), which they join by with [`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode) from anywhere. Players on its own network still join at its address. The relay takes 16 players a game at most, its host not counted. A game in a browser, which cannot listen, always hosts through the relay alone, on no port.

**Exceptions**

- `ArgumentOutOfRangeException`: A port outside 0 to 65535, or no room for a player.
- `AbyssException`: `AbyssStatus.Network` where the port is another program's, or the relay's address names no machine.

### Serve

```csharp
public void Serve(int port = 7777, int maxPlayers = 8, NetKey? key = null, bool relay = false)
```

Serves on `port` for `maxPlayers`, playing none of its own: a dedicated server. What it did before is stopped first.

**Parameters**

- `port`: The port, on every network of this machine: [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) unless it says; 0 for one the system picks.
- `maxPlayers`: How many players at most.
- `key`: Where it names one, only players with a [`NetToken`](abyss.core.nettoken.md) made with it join; with none, anyone who plays the same version does.
- `relay`: Whether it serves through the engine's relay too, as [`GameNetwork.Host`](abyss.core.gamenetwork.md#host) does; in a browser, always.

**Exceptions**

- `ArgumentOutOfRangeException`: A port outside 0 to 65535, or no room for a player.
- `AbyssException`: `AbyssStatus.Network` where the port is another program's, or the relay's address names no machine.

### Join

```csharp
public void Join(string address, NetToken? token = null)
```

Joins the server at `address` as a player: [`NetClient.IsConnected`](abyss.core.netclient.md#isconnected) once it takes the player, [`NetClient.JustDisconnected`](abyss.core.netclient.md#justdisconnected) where it refuses. What it did before is stopped first.

**Parameters**

- `address`: A machine and a port - `192.168.1.20:7777`, `play.example.com` - [`GameNetwork.DefaultPort`](abyss.core.gamenetwork.md#defaultport) where it names none, joined over UDP; or a WebSocket's, `ws://play.example.com:7777`. A game in a browser, which has no UDP, joins every address over a WebSocket: `wss://` on a page served over https, which may open no other.
- `token`: The token the game's backend made for this player, for a server that takes only players with one; none for a server that takes anyone.

**Exceptions**

- `ArgumentException`: No address.
- `AbyssException`: `AbyssStatus.Network` where it names no machine.

### JoinByCode

```csharp
public void JoinByCode(string code, NetToken? token = null)
```

Joins the game of `code` through the relay its host hosts through ([`GameNetwork.Host`](abyss.core.gamenetwork.md#host) with `relay: true`), from anywhere: [`NetClient.IsConnected`](abyss.core.netclient.md#isconnected) once its server takes the player, [`NetClient.JustDisconnected`](abyss.core.netclient.md#justdisconnected) where it refuses, or the relay has no game of the code ([`NetLeaveReason.NoSuchGame`](abyss.core.netleavereason.md)). What it did before is stopped first.

**Parameters**

- `code`: The host's [`NetServer.JoinCode`](abyss.core.netserver.md#joincode): six letters and digits, in any case, spaces and dashes skipped.
- `token`: The token the game's backend made for this player, for a host that takes only players with one; none for one that takes anyone.

**Exceptions**

- `ArgumentException`: No code, or what is no code.
- `AbyssException`: `AbyssStatus.Network` where the relay's address names no machine.

### Simulate

```csharp
public void Simulate(float ping, float loss)
```

Makes the network worse than it is, on purpose, to try the game on one machine as players far away would play it: what this copy sends held for half of `ping` - so a round trip between two copies that both make it is that much longer - and a `loss` share of it lost. Kept across hosting, serving and joining; 0 and 0 for the network as it is.

**Parameters**

- `ping`: Seconds more to a round trip, 0 to 20.
- `loss`: The share of what is sent lost, 0 to 1.

**Exceptions**

- `ArgumentOutOfRangeException`: A ping outside 0 to 20 seconds, or a loss outside 0 to 1.

The editor's Play makes it as Project Settings' Multiplayer says, and a built game as `--ping` and `--loss` on its command line do.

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
