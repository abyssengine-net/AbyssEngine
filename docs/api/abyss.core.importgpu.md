# ImportGpu

Enum in `Abyss.Core`, from `Abyss.Core`.

Which GPUs a texture is imported for, which decides the formats it can take.

```csharp
public enum ImportGpu : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Desktop` | 0 | A desktop's, and a browser's on one, which sample the BC formats: what the editor draws with. |
| `Mobile` | 1 | A phone's or a tablet's, which samples ASTC. |
