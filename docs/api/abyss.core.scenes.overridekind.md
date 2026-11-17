# OverrideKind

Enum in `Abyss.Core.Scenes`, from `Abyss.Core`.

What an instance did of its prefab, as a line of its Overrides list says it.

```csharp
public enum OverrideKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Changed` | 0 | A component the prefab gives it, some of whose fields it holds otherwise. |
| `AddedComponent` | 1 | A component it carries that the prefab does not give it. |
| `AddedEntity` | 2 | An entity the scene put inside the instance, with everything under it. |
| `RemovedComponent` | 3 | A component the prefab gives it that it took off. |
