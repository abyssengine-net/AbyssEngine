# NetRelayStatus

Enum in `Abyss.Core`, from `Abyss.Core`.

What the relay a server hosts through is doing for it ([`NetServer.RelayStatus`](abyss.core.netserver.md#relaystatus)).

```csharp
public enum NetRelayStatus : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | It hosts through no relay. |
| `Opening` | 1 | Asking the relay for a game, for a few moments. |
| `Open` | 2 | The relay carries the game: players join it by its [`NetServer.JoinCode`](abyss.core.netserver.md#joincode). |
| `Busy` | 3 | The relay takes no more games for now. |
| `Unreachable` | 4 | The relay did not answer for ten seconds: no way to it, or it is down. |
| `Lost` | 5 | The relay no longer has the game, and its players there were let go: it started again, or nothing came from this server for ten seconds. |
| `OtherVersion` | 6 | The relay speaks another version: the engine is too old for it. |
| `UnknownProject` | 7 | The relay carries no game of this game's online project: the game is linked to none (Project Settings \> Services), or to one the relay does not know. |
| `OverAllowance` | 8 | The game's online project used what it may of the relay for now. |
