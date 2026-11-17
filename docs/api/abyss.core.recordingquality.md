# RecordingQuality

Enum in `Abyss.Core`, from `Abyss.Core`.

How good a recorded video's pictures are: how many bits a second they take. Mirrors `abyss_core::record::Quality`.

```csharp
public enum RecordingQuality : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Low` | 0 | A twentieth of a bit a pixel. |
| `Medium` | 1 | A tenth of a bit a pixel: 12 million bits a second at 1920 by 1080 and 60. |
| `High` | 2 | A fifth of a bit a pixel. |
