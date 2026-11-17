# SubEmitterTrigger

Enum in `Abyss.Core`, from `Abyss.Core`.

What a parent's particle does that fires a sub-emitter.

```csharp
public enum SubEmitterTrigger
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Birth` | 0 | As it is sent out: a cycle that goes where it goes for as long as it lives. |
| `Collision` | 1 | As it meets something: one cycle where it met it. |
| `Death` | 2 | As its life ends: one cycle where it ended. |
