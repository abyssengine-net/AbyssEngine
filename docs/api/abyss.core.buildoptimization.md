# BuildOptimization

Enum in `Abyss.Core`, from `Abyss.Core`.

What a built game is made for: its executable compiled - the engine's Rust, which most of it is; the game's C\# is compiled as it is either way - and its packs compressed, LZ4 for speed and Zstd for size. A game for the web is made for size whatever it says, and its add-ons always are.

```csharp
public enum BuildOptimization
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Speed` | 0 | As fast as the engine runs and loads. |
| `Size` | 1 | As small as it can be, some of the engine's speed and its loading given for it. |
