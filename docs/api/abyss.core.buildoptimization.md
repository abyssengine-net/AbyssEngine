# BuildOptimization

Enum in `Abyss.Core`, from `Abyss.Core`.

What a built game's executable is compiled for: the engine's Rust, which most of it is; the game's C\# is compiled as it is either way.

```csharp
public enum BuildOptimization
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Speed` | 0 | As fast as the engine runs. |
| `Size` | 1 | As small as it can be, some of the engine's speed given for it. |
