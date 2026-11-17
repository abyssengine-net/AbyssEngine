# SceneEntityId

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The name a scene file gave this entity, carried in the world so a later save writes it again.

```csharp
public struct SceneEntityId
```

## Remarks

**An id must survive a save**, as overrides outside a document point inside it by id: one minted fresh at each capture would silently dangle every override naming it once the prefab is saved.

**It is the id of the document owning the entity**, not always the one being saved: an entity a prefab supplied carries the prefab's id, as an override names that; one of the scene carries the scene's.

One `ulong`, all 64 bits held exactly by a [`FieldValue`](abyss.core.fieldvalue.md).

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
