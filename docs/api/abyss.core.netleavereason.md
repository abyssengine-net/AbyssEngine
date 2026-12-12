# NetLeaveReason

Enum in `Abyss.Core`, from `Abyss.Core`.

Why a player left a server, or a player's connection to it ended.

```csharp
public enum NetLeaveReason : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | It has not. |
| `Left` | 1 | The player left: quit, or stopped. |
| `Kicked` | 2 | The server let the player go: kicked, or the server stopped. |
| `TimedOut` | 3 | Nothing came from the other side for ten seconds: gone without a word, or never answered. |
| `ServerFull` | 4 | The server had no room for another player. |
| `OtherVersion` | 5 | The server plays another version of the game. |
| `Failed` | 6 | The connection failed: what came could not be read. |
| `TokenRefused` | 7 | The server takes only players with a connect token, and this one had none, or one that expired, was spent or was made with another key; or the server takes anyone, and this player gave a token. See [`NetToken`](abyss.core.nettoken.md). |
| `Unreachable` | 8 | The system would not send to the server: no way to it, or on iOS, the player has not let the game reach the local network (Settings \> Privacy & Security \> Local Network). A player still joining tries for 30 seconds of play first, not counting the time iOS stops the game to ask the player. |
| `NoSuchGame` | 9 | The relay has no game of the code joined by ([`GameNetwork.JoinByCode`](abyss.core.gamenetwork.md#joinbycode)): there never was one, or it ended. |
| `RelayBusy` | 10 | The relay takes no more for now: too many games, or too many codes tried from this player's network. |
