# PrefabPart

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The marker on an entity a prefab supplied inside an instance, saying which prefab: what tells it apart from one the scene added there.

```csharp
public struct PrefabPart
```

## Remarks

It is what an editor locks: a prefab's own entities keep its arrangement (an instance cannot remove or move one, only change its values), while what a scene added inside is the scene's to move, copy or delete. A load adds it and it is never written, since the file implies it from the prefab's contents. The prefab is the one whose file holds the entity (an inner instance's own, if it supplied it), stored as two `ulong`s like [`PrefabInstance`](abyss.core.scenes.prefabinstance.md)'s.

## Fields

### Low

```csharp
public ulong Low
```

Bytes 0 to 7 of the prefab's identity.

### High

```csharp
public ulong High
```

Bytes 8 to 15 of the prefab's identity.
