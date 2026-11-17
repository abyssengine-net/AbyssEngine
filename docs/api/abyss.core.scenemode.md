# SceneMode

Enum in `Abyss.Core`, from `Abyss.Core`.

What a scene loaded while a game plays does to the scenes there are already.

```csharp
public enum SceneMode
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Single` | 0 | Every other scene is unloaded once this one is shown; what is in no scene stays. |
| `Additive` | 1 | The scenes there are stay, and this one is shown beside them. |
