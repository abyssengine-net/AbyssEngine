# NotedInEditor\<T\>

Delegate in `Abyss.Core`, from `Abyss.Core`.

What the Inspector says under a `T` on `entity`, from what the entity is now: a mesh collider saying a dynamic body meets its mesh as its hull. Null or empty to say nothing.

```csharp
public delegate string? NotedInEditor<T>(World world, ulong entity, in T component);
```

## Type parameters

- `T`: 

**Parameters**

- `world`: The world, on the engine thread.
- `entity`: The entity the component is on.
- `component`: The component as it is now.
