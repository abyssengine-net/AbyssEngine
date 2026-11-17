# WindowStateAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct as an editor window's state ([`Schedule.EditorWindow`](abyss.core.schedule.md#editorwindowt)): its fields drawn with the Inspector's rows by [`EditorUi.Fields`](abyss.core.editorui.md#fieldst), and kept by the editor for each person, in the project's cache, from one start to the next. No entity carries it, and Add Component does not offer it.

```csharp
public sealed class WindowStateAttribute : Attribute
```

## Remarks

What it starts as is what its fields' initializers say, where nothing is kept yet; a field kept that the struct no longer has is passed over, and one renamed is found by [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md), as a project's settings are.
