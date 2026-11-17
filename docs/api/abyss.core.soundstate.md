# SoundState

Enum in `Abyss.Core`, from `Abyss.Core`.

How far along a sound is.

```csharp
public enum SoundState : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Stopped` | 0 | Over, stopped, or never asked for. |
| `Waiting` | 1 | Asked for, and waiting for its clip to land. |
| `Playing` | 2 | Playing. |
| `Paused` | 3 | Paused. |
