# BusEffectKind

Enum in `Abyss.Core`, from `Abyss.Core`.

A kind of effect a bus of the mix runs, by the engine's number for it.

```csharp
public enum BusEffectKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Reverb` | 0 | A room's reverberation. |
| `LowPass` | 1 | Takes away what is above a frequency. |
| `HighPass` | 2 | Takes away what is below a frequency. |
| `Eq` | 3 | Lifts or lowers the lows, a band in the middle, and the highs. |
| `Delay` | 4 | An echo, which feeds back into itself. |
| `Compressor` | 5 | Turns down what is louder than a threshold. |
| `Distortion` | 6 | Clips what is driven past full scale. |
