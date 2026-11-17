# EditorWindowDraw

Delegate in `Abyss.Core`, from `Abyss.Core`.

What an editor window draws, once a frame while it shows; see [`Schedule.EditorWindow`](abyss.core.schedule.md#editorwindow).

```csharp
public delegate void EditorWindowDraw(EditorUi ui, World world);
```

**Parameters**

- `ui`: What it is drawn with.
- `world`: The editor's world, to read as it draws.
