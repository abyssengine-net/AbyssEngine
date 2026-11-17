# ActionState

Enum in `Abyss.Core`, from `Abyss.Core`.

How an action — a clip played from code — is getting on, or how it ended.

```csharp
public enum ActionState
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unknown` | 0 | No action of its id is known on the animator: never played there, one of the oldest of the last 64 it kept the ends of, or played before the game was edited and played again. |
| `Playing` | 1 | It plays, or waits to: for the animator, or its controller, to be there. |
| `Played` | 2 | It played to its end. |
| `Stopped` | 3 | It was stopped from code before its end, or the layer it played on was taken out of its controller. |
| `Replaced` | 4 | Another action took its place before its end. |
| `Refused` | 5 | It never played: one of a higher priority played on its layer. |
