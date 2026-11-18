# TexturePlatform

Enum in `Abyss.Core`, from `Abyss.Core`.

The platforms a texture's import may be overridden for, each a tab beside its Default.

```csharp
public enum TexturePlatform
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Desktop` | 0 | Windows, Linux and macOS, whose GPUs take the same formats. |
| `Web` | 1 | A game in a browser, whose download its textures' sizes make longer. |
| `Android` | 2 | Android's phones and tablets, whose GPUs sample ASTC and no BC format. |
| `IOS` | 3 | iPhones and iPads, whose GPUs sample ASTC, and the iOS Simulator, which samples no BC format. |
