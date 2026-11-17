# ImportIndexFormat

Enum in `Abyss.Core`, from `Abyss.Core`.

How big each number of an imported mesh's index buffer is: its Index Format.

```csharp
public enum ImportIndexFormat : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Auto` | 0 | Two bytes where every vertex can be named in them, 65,535 vertices or fewer, and four where not. |
| `UInt16` | 1 | Two bytes, for every mesh they can name every vertex of; four for a mesh they cannot. |
| `UInt32` | 2 | Four bytes, whatever the mesh. |
