# Leaving

Enum in `Abyss.Core`, from `Abyss.Core`.

When a state may be left.

```csharp
public enum Leaving
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Condition` | 0 | As soon as its condition stops holding. |
| `End` | 1 | When its clip is done, or at the end of a lap for one that loops. |
| `After` | 2 | Once it has played for at least [`ControllerState.After`](abyss.core.controllerstate.md#after) seconds. |
