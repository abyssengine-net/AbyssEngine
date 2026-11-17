# DepthOfFieldMode

Enum in `Abyss.Core`, from `Abyss.Core`.

How a depth of field blurs what is out of focus.

```csharp
public enum DepthOfFieldMode : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Gaussian` | 0 | A plain blur: cheaper. |
| `Bokeh` | 1 | A lens's blur, each bright point a disc of light: finer and dearer. |
