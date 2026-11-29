# PrefabUnpack

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Turns a prefab instance into the scene's own entities. Unpack leaves each instance it contained as an instance of its own prefab; Unpack Completely leaves no instances under it.

```csharp
public static class PrefabUnpack
```

## Remarks

Nothing is rebuilt: the entities stay the same, drawn and placed as they are, with the scene's overrides. What goes is what made them an instance: the root's marker naming the prefab, each part's marker naming its owner, and the names the prefab gave its parts. Those names are the prefab's, the same in every instance, so two unpacked instances would put two entities of each name in the scene; so each part gets a name of its own when the scene is next written, as a copy does ([`Copied`](abyss.core.scenes.scenefile.md#copied)).

A contained instance stays one unless unpacking completely: its root is marked with its own prefab, as an instance in the scene is, and given a name of its own, while its descendants keep the names their prefab gave them, which is how a scene records its overrides there. So does an instance the scene added inside, which was already its own; unpacking completely unpacks that too. What the scene added inside is already the scene's, and keeps its name.

## Methods

### Unpack

```csharp
public static Unpacked? Unpack(World world, ulong root, bool completely, IPrefabSource prefabs)
```

Unpacks the instance whose root is `root`.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's root.
- `completely`: Whether the instances it holds are unpacked too.
- `prefabs`: Where its prefab is read, to find which of its parts are instances it holds.

**Returns** What it took and gave, or null where `root` is no instance's root.

### Repack

```csharp
public static void Repack(World world, ulong root, Unpacked unpacked, Func<ulong, ulong>? now = null)
```

Makes what `unpacked` unpacked an instance again, as it was.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's root.
- `unpacked`: What unpacking it took and gave.
- `now`: The entity each is now, where it was made again since as another.
