# SceneEditKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a person did to a component's handles in the Scene view.

```csharp
public enum SceneEditKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Moved` | 0 | A dot dragged: [`SceneEdit.Index`](abyss.core.sceneedit.md#index) to [`SceneEdit.At`](abyss.core.sceneedit.md#at). |
| `Added` | 1 | A dot added on line [`SceneEdit.Index`](abyss.core.sceneedit.md#index), at [`SceneEdit.At`](abyss.core.sceneedit.md#at); dragged on from there. |
| `Deleted` | 2 | Dot [`SceneEdit.Index`](abyss.core.sceneedit.md#index) deleted. |
| `PointMoved` | 3 | Point [`SceneEdit.Index`](abyss.core.sceneedit.md#index) moved to [`SceneEdit.Point`](abyss.core.sceneedit.md#point). |
| `PointAdded` | 4 | A point added on 3D line [`SceneEdit.Index`](abyss.core.sceneedit.md#index), at [`SceneEdit.Point`](abyss.core.sceneedit.md#point). |
| `PointDeleted` | 5 | Point [`SceneEdit.Index`](abyss.core.sceneedit.md#index) deleted, of those picked one at a time. |
