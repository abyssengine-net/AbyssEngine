# HideInInspectorAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Leaves a field out of the inspector's normal view.

```csharp
public sealed class HideInInspectorAttribute : Attribute
```

## Remarks

The field is still stored, saved in a scene and read by systems, and the Debug view still lists it — Debug is everything the entity carries. On a field holding a struct it hides everything inside it.
