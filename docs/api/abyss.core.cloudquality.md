# CloudQuality

Enum in `Abyss.Core`, from `Abyss.Core`.

How many pixels and steps a camera's clouds are drawn with: how much they cost.

```csharp
public enum CloudQuality : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Low` | 0 | A sixteenth of the pixels, a quarter of them each frame in turn, and few steps: for phones. |
| `Medium` | 1 | A quarter of the pixels. |
| `High` | 2 | A quarter of the pixels and twice the steps. |
