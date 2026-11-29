# WindowStateAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct as an editor window's state ([`Schedule.EditorWindow`](abyss.core.schedule.md#editorwindowt)): its fields are drawn with the Inspector's rows by [`EditorUi.Fields`](abyss.core.editorui.md#fieldst), and the editor keeps it per person in the project's cache across restarts. No entity has it, and Add Component does not offer it.

```csharp
public sealed class WindowStateAttribute : Attribute
```

## Remarks

With nothing kept yet, fields start at their initializers; a kept field the struct no longer has is skipped, and a renamed one is found through [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md), as for project settings.
