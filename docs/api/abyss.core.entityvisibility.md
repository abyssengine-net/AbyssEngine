# EntityVisibility

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether an entity is drawn, as Bevy's `Visibility` on it says; see [`World.SetVisibility`](abyss.core.world.md#setvisibility).

```csharp
public enum EntityVisibility
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Inherited` | 0 | Drawn where what is above it is; drawn at the top of the hierarchy. |
| `Hidden` | 1 | Not drawn, nor anything under it set to Inherited. Its systems still see it. |
| `Visible` | 2 | Drawn even under a hidden parent. |
