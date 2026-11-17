# ExecuteAlwaysAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plugin that runs while its game is edited, as well as while it plays.

```csharp
public sealed class ExecuteAlwaysAttribute : Attribute
```

## Remarks

**For what the editor should show as the game is edited**: something placed from numbers the Inspector edits, a trajectory drawn for a level designer. A Rust plugin is marked `plugin!(#[execute_always] Placing)`. It is part of the game and runs in the built game too; what only the editor needs goes in a plugin marked [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md).

Built as the editor opens the game and again at every Play from freshly loaded C\#, so its statics start as initialized. Its systems run every frame the editor draws, not only when the scene changes. In play they run before the game's other systems, as [`Schedule.AddPlugins`](abyss.core.schedule.md#addplugins) builds them first; a pause holds them with the rest.

What its systems change while editing stays changed and is saved with the scene; one that should act only in play reads [`World.GameMode`](abyss.core.world.md#gamemode). What they change during Play is put back at Stop.

Not inherited, so marking one never makes another run while editing unannounced.
