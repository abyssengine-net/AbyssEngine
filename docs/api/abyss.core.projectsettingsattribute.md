# ProjectSettingsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct in a game's or package's code as project settings: a resource every world has from the start, read by systems with [`Res<T>`](abyss.core.res-1.md); a Project Settings page titled [`ProjectSettingsAttribute.Title`](abyss.core.projectsettingsattribute.md#title), its fields edited with the Inspector's rows; and `settings/<file>.json`, which a built game's pack carries.

```csharp
public sealed class ProjectSettingsAttribute : Attribute
```

## Remarks

A field the project's file does not set starts at its initializer; a field the file names that the struct no longer has is skipped, and a renamed one is found through [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).

A game may change them while it runs, with [`ResMut<T>`](abyss.core.resmut-1.md), for that run only: the file is the project's, written only by Project Settings, and Play and Stop in the editor restore the project's values.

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

The file they are kept in, without `.json`, under `settings`: by default the title in small letters, a hyphen between its words - `physics-2d`. Said to keep a file as the title changes.
