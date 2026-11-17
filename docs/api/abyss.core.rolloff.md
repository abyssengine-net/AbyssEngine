# Rolloff

Enum in `Abyss.Core`, from `Abyss.Core`.

How a 3D sound's volume falls with its distance from the listener.

```csharp
public enum Rolloff : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Logarithmic` | 0 | The minimum distance over the distance: loud near and falling fast, then slowly, held at what it is at the maximum distance beyond it. |
| `Linear` | 1 | Straight from the whole of it at the minimum distance to nothing at the maximum. |
