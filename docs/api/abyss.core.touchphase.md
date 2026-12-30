# TouchPhase

Enum in `Abyss.Core`, from `Abyss.Core`.

What a finger does, as [`World.SimulateTouch`](abyss.core.world.md#simulatetouch) writes it.

```csharp
public enum TouchPhase
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Started` | 0 | It comes down. |
| `Moved` | 1 | It moves. |
| `Ended` | 2 | It lifts. |
| `Canceled` | 3 | The system takes it, as a phone does for a call. |
