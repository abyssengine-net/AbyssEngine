# SceneWriting

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

How a scene is written: what a project says of every scene it saves.

```csharp
public record SceneWriting
```

## Remarks

Reading takes nothing of the kind. A field a file leaves out comes back as a load starts it, whichever way the file was written, so a scene written one way opens in a project set the other.

## Properties

### Default

```csharp
public static SceneWriting Default { get; }
```

What a project that says nothing writes: only what a load would not give back.

### ForceSerializeAllFields

```csharp
public bool ForceSerializeAllFields { get; init; }
```

Whether every field of every component is written, even one a load would give the same value: what [`SerializeAllFieldsAttribute`](abyss.core.serializeallfieldsattribute.md) does for one component, done for all.

Off, a scene records only what was chosen: a field holding its load-time default is not stored. Files are short and a diff shows only the change someone made, but a default changed in a later build (the game's, or Bevy's in an upgrade) changes every scene that omitted the field.

On, a scene writes every field it can hold, and every component another would add back, so a written value keeps its meaning whatever a later build defaults to: longer files, for a team that would rather review them than find a scene changed underneath it.

The editor reads it from the game's project file, shared by the whole team: `<AbyssForceSerializeAllFields>true</AbyssForceSerializeAllFields>`. Either way, what a file cannot hold is omitted, and a prefab instance writes only its differences from the prefab.
