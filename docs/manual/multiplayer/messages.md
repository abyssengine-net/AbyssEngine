# Servers, players and messages

`world.Network` connects copies of a game: a server and the players who join it. A server and its players send each other messages, structs of the game's own, over channels that deliver them surely or not.

A server takes players over UDP on Windows, Linux, macOS, Android and iOS, and over WebSockets from a browser, so they all play together. Everything it sends is encrypted (see [Who may join](#who-may-join)). To copy entities from the server to its players, see [Replication](replication.md).

## Start and stop

| Call | Description |
| --- | --- |
| `Host(port, maxPlayers, key, relay)` | Serves and plays at once: a host. Its own player is one of `maxPlayers`. |
| `Serve(port, maxPlayers, key, relay)` | Serves with no player of its own: a dedicated server. |
| `Join(address, token)` | Joins the server at an address, such as `192.168.1.20:7777` or `play.example.com`, or a WebSocket's, such as `ws://play.example.com:7777`. |
| `JoinByCode(code, token)` | Joins the game of a code, through the relay (see [Players anywhere](#players-anywhere)). |
| `Stop()` | Stops, telling the other side. The game stops its network as it ends, too. |

The port is 7777 unless you give one, and 0 asks the system for any free port, which `Port` then says. The key and the token are for a server that takes only the players your backend lets in (see [Who may join](#who-may-join)). `IsServer`, `IsClient`, `IsHost` and `IsActive` say what the game is doing.

A built game started with `--host`, `--serve`, `--join address` or `--code code` on its command line hosts, serves or joins by itself, before its code runs, on `--port` or 7777; with `--relay` as well, it hosts or serves through the relay too. Start a dedicated server with no window as `./SpaceRace --headless --serve` (see [Without a window](../graphics/display.md#without-a-window)). `world.Application.Arguments` is the whole command line, for options of the game's own.

## Players anywhere

A host on a home network is reached by players on the same network, and by others only once its router forwards the port to it, which few players know how to do. Host with `relay: true` and players reach it from anywhere through the engine's relay: a moment later the relay gives the host a code of six letters and digits, such as `K7Q2MX`, which its players join by. Players on its own network still join at its address.

```csharp
// The host's menu.
world.Network.Host(relay: true);

// Each frame, until there is a code to show.
if (context.Network.Server.JoinCode is { } code)
{
    CodeLabel.Text = code;
}

// A player's menu, with the code the host's player told them.
world.Network.JoinByCode(typedCode);
```

| Member | Description |
| --- | --- |
| `Server.JoinCode` | The code, for the game to show. Null until the relay gives it, and once the relay no longer has the game. |
| `Server.RelayStatus` | What the relay is doing for the server: `Opening` for a moment, then `Open`. `Busy`, `Unreachable`, `Lost`, `OtherVersion`, `UnknownProject` or `OverAllowance` say why players cannot join by the code. |
| `JoinByCode(code, token)` | Joins the game of a code, typed in any case, with spaces or dashes. A code of no game ends the join at once, with `DisconnectReason` `NoSuchGame`. |

The engine's relay carries the games of [online projects](../editor/online-projects.md), so link the game to one before it hosts this way. A game hosts as the project it is linked to, and a build as the one it was linked to when it was built. A game linked to none, or to a project that was removed, is refused with `UnknownProject`. During the beta the relay is free, with a limit on the traffic each project passes in a month; past it, hosting is refused with `OverAllowance` until the next month.

The relay passes on what the host and its players send each other without reading it, as it is encrypted between them. It takes up to 16 players a game, the host not counted. A game in a browser joins by a code as any other game does, and hosts this way alone (see [Players in a browser](#players-in-a-browser)).

A code is not a password: anyone who has it can join, as anyone with an address can. To let in only the players your backend chooses, give the host a key and each player a token (see [Who may join](#who-may-join)). A code works wherever players find each other, too: in the engine's [lobbies](#lobbies), in a lobby of another service, such as Steam's, or in a chat message.

## Lobbies

A game hosted through the relay is listed for players to find once its lobby has a name. `world.Network.Server.Lobby` is the host's lobby, and `world.Network.Lobbies` the lists players choose from.

```csharp
// The host's menu.
world.Network.Host(relay: true);
world.Network.Server.Lobby.Name = "Canyon race";
world.Network.Server.Lobby["mode"] = "race";

// A player's menu: the race lobbies, the fullest with room first.
NetLobbyListResult races = await world.Network.Lobbies.List(new Dictionary<string, string> { ["mode"] = "race" });
if (races.Failure is { } failure)
{
    Status.Text = $"No lobbies: {failure.Message}";
}

// Or straight into the fullest with room.
NetLobbyResult joined = await world.Network.Lobbies.QuickJoin();
```

The host's lobby, `Server.Lobby`:

| Member | Description |
| --- | --- |
| `Name` | The name of the host's lobby, 64 characters at most. The game has a lobby while the name isn't empty or blank: it opens once the relay gives the game its code. |
| `Listed` | Whether the lobby is in the lists. A lobby that isn't is found by its code alone. Listed unless you say otherwise. |
| `Lobby[key]` | A property of the lobby, which players filter the lists on: up to 16, each key 32 letters, digits, `_`, `-` or `.`, each value 128 characters. Set to null, it's removed. |
| `IsOpen` | Whether the lobby service has the host's lobby now. |

The lists, `Lobbies`:

| Member | Description |
| --- | --- |
| `List(where)` | The listed lobbies that have each property `where` names: those with room first, the fullest first, 100 at most. |
| `Find(code)` | The lobby of a code, listed or not; no lobby for none. |
| `QuickJoin(where)` | Joins the fullest listed lobby with room, as `JoinByCode` does; no lobby, joining nothing, when none has room. |

A `NetLobby` has its `Code`, `Name`, `Players`, `MaxPlayers`, `Properties` and `HasRoom`. `List` gives a `NetLobbyListResult` with its `Lobbies`, and `Find` and `QuickJoin` a `NetLobbyResult` with its `Lobby`.

Set the lobby's name, listing and properties as often as you like, every frame if you like: the engine sends them once they change, at most once a second, and the number of players as they come and go. The lobby closes as the host stops, or when the relay no longer has its game. Players see the lobbies of their own online project and their own version alone, the games they can join. When the lobbies can't be listed or found, the result's `Failure` says why, and nothing is thrown: its `Error` is `NoProject` in a game linked to no online project, `NotConnected` when the lobby service can't be reached, and `Refused` when it refused. `CanRetry` says whether asking again later can work, and `Message` what happened, for the log.

## Players in a browser

A browser has no UDP, so a server also listens for WebSockets on the TCP port of the same number, 7777 unless you give another. A game in a browser joins every address over a WebSocket: `Join("play.example.com")` there opens `ws://play.example.com:7777`. A desktop player can join over one too, with a `ws://` address.

A game in a browser whose page is opened with `?join=` - `https://example.com/game/?join=play.example.com` - joins that server as it starts, as `--join` does on a desktop: a link that plays on a server. With `?code=` it joins the game of that code through the relay, as `--code` does, and `?relay=` names another relay, as `--relay` does.

A page served over https may open only `wss://`, which is encrypted by TLS. The server speaks plain `ws://`, so put a proxy with a certificate in front of it, such as Caddy or nginx, that passes WebSockets on.

A page cannot listen, so a game in a browser always hosts and serves through the relay alone, on no port, with `relay: true` or without: every player joins by the code.

## On phones

iOS asks the player to allow the game onto their local network the first time it joins a game there, saying it is to play with other players on the network. A game that hosts is not asked, and players on the network join it either way; a game that only joins servers on the internet is never asked. Android asks nothing.

iOS stops the game while it asks, and a join waits for the answer: allowed, it goes on at once. A player who does not allow it, or turns it off later in **Settings > Privacy & Security > Local Network**, cannot reach a game on the network: the system refuses what the game sends, and after 30 seconds of that the join ends, or the game they play leaves, with `DisconnectReason` `Unreachable`. Tell them where to allow it, and let them try again.

## More players in the editor

**Project Settings > Multiplayer** sets **Players in Play**, up to 4. With more than one, Play opens a window of the game for each other player, each a copy of it running on its own as the editor last built it, and Stop closes them. What each says in its log shows in **Logs**, from `player 2` on.

With **Connect Automatically**, Play hosts by itself and every other window joins it, before the game's code runs, so every player is connected as the game starts. Turn it off for a game whose own menu hosts and joins.

With **Through Relay** as well, Play hosts through the engine's relay, and the other windows join by its code once the relay gives it, as players on the internet would: a way to try the relay before the game ships. The game must be linked to an [online project](../editor/online-projects.md). If the relay doesn't take the game, **Logs** says why, and the other windows join on this computer.

**Simulated Ping** and **Simulated Packet Loss** make Play's network worse on purpose, every player's, to try the game as players far away would play it: milliseconds more to each round trip, and the percent of packets lost. A game makes the same with `world.Network.Simulate(ping, loss)`, and a built game with `--ping 150 --loss 5` on its command line.

## Messages

Mark a `partial` struct `[NetMessage]` to send it. It crosses as its bytes, so it holds numbers, `bool`s, vectors, enums, fixed texts and structs of these, but no `string`, array or class.

```csharp
[NetMessage]                                        // surely, in the order sent
public partial struct ChatLine
{
    public NetPlayer From;
    public FixedText128 Text;
}

[NetMessage(Channel = NetChannel.UnreliableSequenced)] // maybe, and only the newest
public partial struct Moved
{
    public Vector2 Position;
}
```

| Channel | Delivery | For |
| --- | --- | --- |
| `ReliableOrdered` | Surely, in the order sent. The default. | Chat, turns, what builds on what came before |
| `Reliable` | Surely, in any order. | A pickup taken, a door opened |
| `UnreliableSequenced` | Maybe, and never older than one already read: a message that arrives after one sent later is dropped. | Where something is, sent many times a second |
| `Unreliable` | Maybe, in any order. | A spark or a sound, soon stale |

A message is read as its own kind alone, so two kinds never mix. A message arrives in the frame after it was sent, and each kind of system reads it once:

- A frame's systems read it in the frame it arrived. It is gone the frame after.
- Fixed systems (`schedule.Fixed`) read it in the first fixed step after it arrived, however many steps a frame takes, none or several.

`Joined`, `Left`, `JustConnected` and `JustDisconnected` are read the same way. Read a kind of message in frame systems or in fixed systems, not both.

## The server's side

`context.Network.Server` is the server's: its players, what they sent, and what to send them.

```csharp
schedule.Add("Chat", [], static context =>
{
    NetServer server = context.Network.Server;
    if (!context.Network.IsServer)
    {
        return;
    }

    foreach (NetReceived<ChatLine> line in server.Received<ChatLine>())
    {
        server.SendToAll(line.Message with { From = line.From });
    }

    foreach (NetPlayer joined in server.Joined)
    {
        server.Send(joined, new ChatLine { Text = "Welcome!" });
    }
});
```

| Member | Description |
| --- | --- |
| `Players` | The players on the server, a host's own among them. |
| `Joined`, `Left` | Who joined and who left this frame, and why they left (`NetLeaveReason`). |
| `Received<T>()` | The messages of kind `T` players sent, each with who sent it. |
| `Send(player, message)` | Sends to one player. |
| `SendToAll(message)`, `SendToAll(message, except)` | Sends to every player, or every player but one. |
| `Kick(player)` | Lets a player go, telling them. |
| `StatsOf(player)` | How the connection to a player is doing (see [How a connection is doing](#how-a-connection-is-doing)). |

## A player's side

`context.Network.Client` is a player's: its connection, what the server sent, and what to send it.

| Member | Description |
| --- | --- |
| `IsConnected`, `IsConnecting` | Whether the server took this player, or is still to answer. |
| `Player` | The server's number for this player, the same on the server and every player's machine. |
| `JustConnected`, `JustDisconnected` | Whether the connection began or ended this frame. |
| `DisconnectReason` | Why it ended: the player left, was kicked, timed out, the server was full, plays another version, its token was refused, the system would not send to the server (`Unreachable`: no way to it, or on iOS the local network not allowed), the relay had no game of the code (`NoSuchGame`), or the relay takes no more for now (`RelayBusy`). |
| `Received<T>()` | The messages of kind `T` the server sent. |
| `Send(message)` | Sends to the server. |
| `Stats` | How this player's connection to the server is doing. |

A host has both sides. What its own player and its server send each other never crosses the network, so the same code serves a host, a dedicated server and a player.

## How a connection is doing

`Client.Stats` and `Server.StatsOf(player)` are what a connection measures of itself, as a `NetStats`. It is all zero for a host's own player, which has no connection.

| Field | Description |
| --- | --- |
| `RoundTripTime` | Seconds from a packet sent to its answer, smoothed. A ping in milliseconds is this times 1000. |
| `PacketLoss` | The share of packets lost lately, 0 to 1. |
| `BytesSentPerSecond`, `BytesReceivedPerSecond` | What the connection moves a second, lately. |
| `CorrectionsPerSecond` | How many times, over the last second, a player put the copies it predicts where the server has them (see [Predicted movement](replication.md#predicted-movement)). None while its prediction agrees with the server, and none on a server. More than a few a second means the predicted systems move a copy otherwise than the server does. |

```csharp
NetStats stats = context.Network.Client.Stats;
Ping.Text = $"{stats.RoundTripTime * 1000f:0} ms";
```

## Versions

A player and a server play together only when they are the same game, version and engine: Player's **Product Name** and **Version** (see [Player settings](../getting-started/build.md#player-settings)) and the engine's version. Another is refused, and the player's `DisconnectReason` is `OtherVersion`.

## Who may join

Everything a server and its players send each other is encrypted, and a packet changed on the way, or sent again by someone else, is dropped.

A server started with no key takes anyone who plays the same version: a game on a home network, or among friends who know the address. To take only the players your game's backend lets in, give the server a `NetKey`, and have the backend give each player a `NetToken` made with it.

```csharp
// Made once, then kept by the server and the backend. Never put it in the game players have.
NetKey key = NetKey.Generate();

// The dedicated server.
world.Network.Serve(key: key);

// The backend, once the player has signed in. It sends token.ToArray() to the player.
NetToken token = NetToken.Create(key, TimeSpan.FromMinutes(1), account: 42, data: "red"u8);

// The player.
world.Network.Join("play.example.com", NetToken.FromBytes(bytes));

// The server, as the player joins.
ulong account = context.Network.Server.AccountOf(player);
ReadOnlySpan<byte> team = context.Network.Server.TokenDataOf(player);
```

| Member | Description |
| --- | --- |
| `NetKey.Generate()`, `FromBytes`, `ToArray` | A new key of 32 random bytes, and the same key kept and read back. |
| `NetToken.Create(key, lifetime, account, data)` | A token for one player, good for `lifetime`, carrying an account number and up to 256 bytes of data. |
| `NetToken.FromBytes`, `ToArray` | A token as the player receives it, and its bytes to send. |
| `Server.AccountOf(player)`, `Server.TokenDataOf(player)` | The account and data in the token a player joined with. |

A token works until it expires, and for one seat: once a player joins with it, it is spent until it expires, even after the player leaves. Make a new one each time a player joins. A player with no token, or one that expired, was spent or was made with another key, is refused, and its `DisconnectReason` is `TokenRefused`. A token lets its player into any server with the same key, so give each server its own key when a player must join only the server you sent them to.

### Tokens from another language

A backend that is not written in C# makes a token itself. A token is 446 bytes, numbers most significant byte first:

| Bytes | Contents |
| --- | --- |
| 4 | `ABT1` |
| 8 | When it expires, in seconds since 1970 (UTC). |
| 32 | The player's key to the server: random bytes. |
| 32 | The server's key to the player: random bytes. |
| 24 | A random nonce. |
| 346 | The sealed part. |

The sealed part is XChaCha20-Poly1305 with the server's key and the nonce, such as libsodium's `crypto_aead_xchacha20poly1305_ietf_encrypt`. Its additional data is `ABT1` and the expiry's 8 bytes. What it seals is 330 bytes: the account (8 bytes), the two keys again, the data's length (2 bytes), and the data with zeros after it to 256 bytes. Its 16-byte tag follows.

## Build errors and warnings

| Code | Cause |
| --- | --- |
| `ABYSS073` | Error: a message must be a `partial` struct, not generic, inside `partial` types. |
| `ABYSS074` | Error: a message holds a reference, such as a `string`. Hold text in a `FixedText64`. |
| `ABYSS075` | Warning: a field holds a number that means something only in this copy of the game, such as an `EntityRef` or a `MeshId`, so the other side reads it as something else. Send what both sides know, such as a `NetPlayer`. |

Mark a number of your own that is valid only while the game runs, such as a handle a native library gives out, `[ProcessLocal]`, so the build warns of it too.

## In the Scripting API

- [GameNetwork](../../api/abyss.core.gamenetwork.md): hosting, serving, joining and stopping.
- [NetServer](../../api/abyss.core.netserver.md) and [NetClient](../../api/abyss.core.netclient.md): the two sides.
- [NetMessageAttribute](../../api/abyss.core.netmessageattribute.md): a struct sent as a message.
- [NetStats](../../api/abyss.core.netstats.md): how a connection is doing.
- [NetRelayStatus](../../api/abyss.core.netrelaystatus.md): what the relay a server hosts through is doing.
- [NetHostedLobby](../../api/abyss.core.nethostedlobby.md): a host's lobby.
- [NetLobbies](../../api/abyss.core.netlobbies.md) and [NetLobby](../../api/abyss.core.netlobby.md): the lobbies players find.
- [NetKey](../../api/abyss.core.netkey.md) and [NetToken](../../api/abyss.core.nettoken.md): who may join a server.
- [ProcessLocalAttribute](../../api/abyss.core.processlocalattribute.md): a number of this running copy of the game alone.

## See also

- [Replication](replication.md)
- [The window and display](../graphics/display.md)
- [A game's start, flows and services](../scripting/lifecycle.md)
