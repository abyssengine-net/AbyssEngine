# ImportTangents

Enum in `Abyss.Core`, from `Abyss.Core`.

Where an imported mesh's tangents come from: its Tangents.

```csharp
public enum ImportTangents : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportTangents.Import`](abyss.core.importtangents.md). |
| `Import` | 1 | The file's, or calculated by MikkTSpace for a mesh that has none. |
| `Calculate` | 2 | Calculated by MikkTSpace, whatever the file has. |
| `None` | 3 | None: sixteen bytes a vertex fewer, for a mesh nothing normal-mapped is drawn on. |
