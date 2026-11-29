# SceneEntityId

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The id a scene file gave this entity, kept in the world so a later save writes it again.

```csharp
public struct SceneEntityId
```

## Remarks

An id must survive a save, since overrides outside a document point inside it by id: an id made fresh at each capture would silently break every override naming it once the prefab is saved. It is the id in the document that owns the entity, not always the one being saved: an entity a prefab supplied has the prefab's id, as overrides name it, and one of the scene has the scene's. One `ulong`, all 64 bits held exactly by a [`FieldValue`](abyss.core.fieldvalue.md).

## Constructors

### SceneEntityId

```csharp
public SceneEntityId(ulong id)
```

Marks an entity with the name its document gave it.

**Parameters**

- `id`: The document-local identity.

## Fields

### Id

```csharp
public ulong Id
```

The identity, as the document writes it.
