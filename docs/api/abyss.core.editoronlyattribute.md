# EditorOnlyAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plugin that is the editor's alone: built and run by the editor, and never by the game on its own.

```csharp
public sealed class EditorOnlyAttribute : Attribute
```

## Remarks

**For what helps whoever edits the game**, above all what is drawn over the Scene panel with [`SystemContext.Gizmos`](abyss.core.systemcontext.md#gizmos): reach, heading, more for what is picked ([`SystemContext.Selection`](abyss.core.systemcontext.md#selection)). Its systems are ordinary systems reading the game's components, which stay data.

**Always running, in the editor:** built as it opens the game, at every Play, and as a rebuilt game loads; its systems run every frame after the game's own, while editing, playing and paused. [`Schedule.AddPlugins`](abyss.core.schedule.md#addplugins), which a game's `Program` uses, passes it over.

Marked [`ExecuteAlwaysAttribute`](abyss.core.executealwaysattribute.md) as well, it is still the editor's alone. Not inherited.
