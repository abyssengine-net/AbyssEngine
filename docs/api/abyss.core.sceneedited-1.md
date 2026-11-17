# SceneEdited\<T\>

Delegate in `Abyss.Core`, from `Abyss.Core`.

Changes `component` as `edit` says: a box collider's side moved to where its dot is dragged. A dot dragged is told of each step of the drag, with the component as it was as the drag began, so where the dot is now is all a change needs.

```csharp
public delegate void SceneEdited<T>(World world, ulong entity, ref T component, in SceneEdit edit);
```

## Type parameters

- `T`: 

**Parameters**

- `world`
- `entity`
- `component`
- `edit`
