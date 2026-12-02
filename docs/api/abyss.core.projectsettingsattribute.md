# ProjectSettingsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct or a class in a game's or package's code as project settings: a Project Settings page titled [`ProjectSettingsAttribute.Title`](abyss.core.projectsettingsattribute.md#title), and `settings/<file>.json`, which a built game's pack carries. A struct is also a resource every world has from the start, read by systems with [`Res<T>`](abyss.core.res-1.md), and holds fixed-size data alone; a class holds text, lists and classes of its own, and is read by C\# with [`WorldSettings.Settings`](abyss.core.worldsettings.md#settingst).

```csharp
public sealed class ProjectSettingsAttribute : Attribute
```

## Remarks

A field the project's file does not set starts at its initializer; a field the file names that the settings no longer have is skipped, and a renamed one is found through [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).

A class, and each class it holds, is `partial`, with a constructor that takes nothing: the source generator writes how its public members are read and written, which a built game needs, as nothing is found by reflection there.

A game may change them while it runs, for that run only: the file is the project's, written only by Project Settings, and Play and Stop in the editor restore the project's values.

## Constructors

### ProjectSettingsAttribute

```csharp
public ProjectSettingsAttribute(string title)
```

Settings shown as the page `title`, kept in the file the title makes.

**Parameters**

- `title`: The page's name in Project Settings: `Physics 2D`.

## Properties

### Title

```csharp
public string Title { get; }
```

The page's name in Project Settings.

### File

```csharp
public string? File { get; init; }
```

The file they are kept in, without `.json`, under `settings`: by default the title in small letters, a hyphen between its words - `physics-2d` - after the file of the page they are under and a hyphen where they are under one - `purchases-google-play`. Said to keep a file as the title changes.

### Parent

```csharp
public Type? Parent { get; init; }
```

The settings whose page theirs is under in Project Settings - another `[ProjectSettings]` struct or class, of the game's or a package's it uses - or null for a page of its own. Its title need only differ from the others' under the same page.
