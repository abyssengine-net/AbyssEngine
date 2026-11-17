# BloomComposite

Enum in `Abyss.Core`, from `Abyss.Core`.

How a bloom's glow is put on the picture.

```csharp
public enum BloomComposite : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `EnergyConserving` | 0 | Mixed in, the picture giving up as much as the glow adds: natural, everything a little soft. |
| `Additive` | 1 | Added on top: only what glows changes, which with a threshold is only what is brighter than it. |
