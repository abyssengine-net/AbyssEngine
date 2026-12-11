# ImportSettingsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct as a [`FileImporter<TSettings>`](abyss.core.fileimporter-1.md)'s settings: a file's are kept in its sidecar, and its Inspector shows each field as a row, as a component's.

```csharp
public sealed class ImportSettingsAttribute : Attribute
```

## Remarks

**Plain values**, as a component's are; what its fields' initializers say where a file says nothing, and a field renamed found by [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).
