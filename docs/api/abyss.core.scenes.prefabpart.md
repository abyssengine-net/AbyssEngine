# PrefabPart

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The mark on an entity a prefab supplied inside an instance, saying which prefab: what tells it from one the scene added there.

```csharp
public struct PrefabPart
```

## Remarks

**What an editor locks.** A prefab's own entities keep its arrangement (an instance cannot remove or move one, only change what it holds), while what a scene added inside is the scene's to move, copy or delete.

Put on by a load and never written, as the file says it by what the prefab holds. The prefab is the one whose file holds the entity, an inner instance's own where it supplied it; two `ulong`s, as [`PrefabInstance`](abyss.core.scenes.prefabinstance.md)'s are.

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
