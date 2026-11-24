# ImportShape

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether a texture is flat or a volume.

```csharp
public enum ImportShape : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Flat` | 0 | A 2D texture. |
| `Volume` | 1 | A 3D texture: its slices laid out in its image in a grid of [`ImportSettings.Columns`](abyss.core.importsettings.md#columns) by [`ImportSettings.Rows`](abyss.core.importsettings.md#rows), left to right and then top to bottom, the first at the top left. Imported as it is, neither scaled, compressed nor given mipmaps; its Texture Type Default or Single Channel. |
