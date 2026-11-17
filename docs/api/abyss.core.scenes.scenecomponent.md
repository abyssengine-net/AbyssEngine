# SceneComponent

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

One component on an entity, and the values of the fields the engine describes.

```csharp
public sealed class SceneComponent
```

## Properties

### Name

```csharp
public required string Name { get; init; }
```

The component's registered name, which is what survives being written down.

### Fields

```csharp
public List<SceneField> Fields { get; init; }
```

The fields and their values, or empty: the component is [derived](abyss.core.scenes.scenedocument.md#derived), or describes no fields.
