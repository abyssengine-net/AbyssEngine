# EditorOnlyAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plugin that belongs to the editor alone: built and run by the editor, never by the game on its own.

```csharp
public sealed class EditorOnlyAttribute : Attribute
```

## Remarks

For what helps whoever edits the game, above all what is drawn over the Scene panel with [`SystemContext.Gizmos`](abyss.core.systemcontext.md#gizmos): ranges, headings, more for the selection ([`SystemContext.Selection`](abyss.core.systemcontext.md#selection)). Its systems are ordinary systems reading the game's components, which stay data.

In the editor it always runs: it is built when the editor opens the game, at every Play and when a rebuilt game loads, and its systems run every frame after the game's, while editing, playing and paused. [`Schedule.AddPlugins`](abyss.core.schedule.md#addplugins), which a game's `Program` uses, skips it. Also marked [`ExecuteAlwaysAttribute`](abyss.core.executealwaysattribute.md), it is still the editor's alone. Not inherited.
