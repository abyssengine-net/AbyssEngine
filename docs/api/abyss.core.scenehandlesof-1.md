# SceneHandlesOf\<T\>

Delegate in `Abyss.Core`, from `Abyss.Core`.

Says the handles of `component`, on `entity`, into `handles`, in the entity's own units: a box collider's dot in the middle of each side.

```csharp
public delegate void SceneHandlesOf<T>(World world, ulong entity, in T component, SceneEditHandles handles);
```

## Type parameters

- `T`: 

**Parameters**

- `world`
- `entity`
- `component`
- `handles`
