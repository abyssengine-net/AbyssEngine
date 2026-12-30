# NetLobbyError

Enum in `Abyss.Core`, from `Abyss.Core`.

What kind of thing kept the lobbies from being listed or found.

```csharp
public enum NetLobbyError
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NoProject` | 0 | The game is linked to no online project (Project Settings \> Services), whose lobbies they are. |
| `NotConnected` | 1 | The lobby service could not be reached: no network, or no answer in time. Trying again later can work. |
| `Refused` | 2 | The lobby service refused, or answered with something that is no lobby: the message says what it answered. |
