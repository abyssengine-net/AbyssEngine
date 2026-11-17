# EditorWindowDraw\<T\>

Delegate in `Abyss.Core`, from `Abyss.Core`.

What an editor window with a state draws, once a frame while it shows; see [`Schedule.EditorWindow`](abyss.core.schedule.md#editorwindowt).

```csharp
public delegate void EditorWindowDraw<T>(EditorUi ui, World world, ref T state);
```

## Type parameters

- `T`: Its state, a [`WindowStateAttribute`](abyss.core.windowstateattribute.md) struct.

**Parameters**

- `ui`: What it is drawn with.
- `world`: The editor's world, to read as it draws.
- `state`: Its state, as the editor keeps it, kept as this leaves it.
