# PrefabSource

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Prefab sources that are not a folder.

```csharp
public static class PrefabSource
```

## Properties

### None

```csharp
public static IPrefabSource None { get; }
```

A source with nothing in it, which is what a world with no project has.

Every instance loaded through it is a note and no entities: a file nobody can read is not guessed at.
