# UiTemplate

Struct in `Abyss.Core.Scenes`, from `Abyss.Core`.

The mark on the top element of a UI template placed in another document's file, saying which document it is an instance of, so the game makes that document's class for it ([`GameUi`](abyss.core.gameui.md)).

```csharp
public struct UiTemplate
```

## Remarks

Put on where [`PrefabInstance`](abyss.core.scenes.prefabinstance.md) is not: on an instance a prefab's own file placed, which a load marks only as the prefab's part. Put on by a load and never written; two `ulong`s, as [`PrefabInstance`](abyss.core.scenes.prefabinstance.md)'s are.

## Properties

### Document

```csharp
public readonly AssetGuid Document { get; }
```

Which document this element's instance is of.

## Fields

### Low

```csharp
public ulong Low
```

Bytes 0 to 7 of the document's identity.

### High

```csharp
public ulong High
```

Bytes 8 to 15 of the document's identity.
