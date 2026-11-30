# WorldSettings

Class in `Abyss.Core`, from `Abyss.Core`.

Reads project settings that are a class: see [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md).

```csharp
public static class WorldSettings
```

## Methods

### Settings\<T\>

```csharp
public static T Settings<T>(this World world) where T : class, IPreferencesData, new()
```

The project's settings class `T` as it is now, outside a system: what the project's file says, or what it starts as. A change made to it lasts until the file is read again: the next Play, or the next edit in Project Settings.

**Type parameters**

- `T`

**Parameters**

- `world`

**Exceptions**

- `InvalidOperationException`: `T` is no settings registered in this world.
