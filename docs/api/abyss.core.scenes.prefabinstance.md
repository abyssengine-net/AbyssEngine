# PrefabInstance

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The mark on an entity that came from a prefab, saying which one.

```csharp
public struct PrefabInstance
```

## Remarks

**A component, not a list the loader kept**, as with which scene an entity is in ([`SceneId`](abyss.core.sceneid.md)): a list goes stale once anything despawns or reparents, and a capture that asks the world cannot be wrong either way.

**An identity, not a path or an index:** a component is plain bytes, and an index means something only in the process that wrote it. An [`AssetGuid`](abyss.core.assetguid.md) is sixteen bytes that mean the same everywhere, which a file writes down already. Two `ulong`s, as a [`FieldValue`](abyss.core.fieldvalue.md) holds all 64 bits of each; only the Inspector's Debug view shows them.

**Only an instance's root carries it.** What is under it is known by being under it, so a capture writes one reference instead of a subtree (see [`Capture`](abyss.core.scenes.scenefile.md#capture-4)); what the prefab supplied there, not the scene, carries [`PrefabPart`](abyss.core.scenes.prefabpart.md).

## Constructors

### PrefabInstance

```csharp
public PrefabInstance(AssetGuid prefab)
```

Marks an entity as the root of an instance of `prefab`.

**Parameters**

- `prefab`: The prefab's identity.

## Properties

### Prefab

```csharp
public readonly AssetGuid Prefab { get; }
```

Which prefab this entity is an instance of.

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
