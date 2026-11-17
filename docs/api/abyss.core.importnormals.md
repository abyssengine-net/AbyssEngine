# ImportNormals

Enum in `Abyss.Core`, from `Abyss.Core`.

Where an imported mesh's normals come from: its Normals.

```csharp
public enum ImportNormals : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportNormals.Import`](abyss.core.importnormals.md). |
| `Import` | 1 | The file's, or calculated as [`ImportNormals.Calculate`](abyss.core.importnormals.md) calculates them for a mesh that has none. |
| `Calculate` | 2 | Calculated, whatever the file has: smooth across an edge whose faces meet flatter than the smoothing angle. |
| `None` | 3 | None: a mesh drawn unlit needs none. |
