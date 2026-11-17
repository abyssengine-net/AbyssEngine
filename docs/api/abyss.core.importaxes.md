# ImportAxes

Enum in `Abyss.Core`, from `Abyss.Core`.

What to do about the axes a model file was authored in.

```csharp
public enum ImportAxes : uint
```

## Remarks

glTF is +Z forward; this engine, following Bevy, is -Z forward.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `AsFile` | 0 | Leave the file's axes alone, which is what this engine has always done. |
| `Convert` | 1 | Turn the geometry into the engine's convention as it is read. |
