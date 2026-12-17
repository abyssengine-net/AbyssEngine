# EditorPreview

Enum in `Abyss.Core`, from `Abyss.Core`.

Which of the editor's previews a model is shown in: each has a camera, a light and a render layer of its own, so both show their models at once and neither sees the other's.

```csharp
public enum EditorPreview : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Inspector` | 0 | The Inspector's, of a model or a material picked in the project. |
| `PackageManager` | 1 | The Package Manager's, of a model a store package shows. |
