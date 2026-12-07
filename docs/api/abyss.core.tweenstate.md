# TweenState

Enum in `Abyss.Core`, from `Abyss.Core`.

How a tween is getting on, or how it ended ([`World.StateOf`](abyss.core.world.md#stateof-8)).

```csharp
public enum TweenState
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unknown` | 0 | No tween has that id, or it ended too long ago to be remembered. |
| `Running` | 1 | Waiting for its delay, or moving. |
| `Done` | 2 | It got where it was going, or was made to ([`World.CompleteTween`](abyss.core.world.md#completetween)). |
| `Stopped` | 3 | It was stopped where it was ([`World.StopTween`](abyss.core.world.md#stoptween)). |
| `Replaced` | 4 | A tween of the same field took its place. |
| `Gone` | 5 | Its entity, or the component it moved, went. |
