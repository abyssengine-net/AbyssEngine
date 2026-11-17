# ImportShapeNormals

Enum in `Abyss.Core`, from `Abyss.Core`.

Where an imported mesh's blend shapes' turns of its normals come from: its Blend Shape Normals.

```csharp
public enum ImportShapeNormals : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportShapeNormals.Import`](abyss.core.importshapenormals.md). |
| `Import` | 1 | The file's, or calculated as [`ImportShapeNormals.Calculate`](abyss.core.importshapenormals.md) calculates them for a shape the file gives none, or where the mesh's own normals are calculated. |
| `Calculate` | 2 | Calculated from where each shape moves the vertices, whatever the file has. |
| `None` | 3 | None: a shape moves the vertices and is lit as the mesh is. |
