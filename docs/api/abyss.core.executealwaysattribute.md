# ExecuteAlwaysAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plugin that runs while its game is edited, as well as while it plays.

```csharp
public sealed class ExecuteAlwaysAttribute : Attribute
```

## Remarks

For what the editor should show during editing: something placed from numbers the Inspector edits, a trajectory drawn for a level designer. A Rust plugin is marked `plugin!(#[execute_always] Placing)`. It is part of the game and runs in the built game too; what only the editor needs goes in a plugin marked [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md).

The editor builds it when it opens the game and again at every Play from freshly loaded C\#, so its statics start initialized. Its systems run every frame the editor draws, not only when the scene changes. During play they run before the game's other systems, as [`Schedule.AddPlugins`](abyss.core.schedule.md#addplugins) builds them first, and pausing holds them with the rest.

Changes its systems make while editing stay and are saved with the scene; a system that should act only in play checks [`World.GameMode`](abyss.core.world.md#gamemode). Changes made during Play are undone at Stop. The attribute is not inherited, so marking one plugin never makes another run during editing.
