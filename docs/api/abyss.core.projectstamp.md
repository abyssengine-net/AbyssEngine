# ProjectStamp

Record in `Abyss.Core`, from `Abyss.Core`.

The engine a project was last opened with, the game's identity, what keeps its history and the online project it is linked to: `settings/project.json`, which the editor reads as it opens the project, asks about when it is another engine than its own, and then writes its own into, giving a game with no identity one.

```csharp
public record ProjectStamp
```

## Remarks

What a newer engine wrote in the file that this one does not know is kept as it is written again.

## Constructors

### ProjectStamp

```csharp
public ProjectStamp(string Engine)
```

The engine a project was last opened with, the game's identity, what keeps its history and the online project it is linked to: `settings/project.json`, which the editor reads as it opens the project, asks about when it is another engine than its own, and then writes its own into, giving a game with no identity one.

**Parameters**

- `Engine`: The engine's version, `0.1.0`.

What a newer engine wrote in the file that this one does not know is kept as it is written again.

## Properties

### Engine

```csharp
public string Engine { get; init; }
```

The engine's version, `0.1.0`.

### Game

```csharp
public AssetGuid Game { get; init; }
```

The game's identity, the same for every build of it: what each pack a build makes is stamped with, so a game attaches no other game's ([`PackStamp`](abyss.core.packstamp.md)). None for a game that has never been opened by an editor giving one.

### VersionControl

```csharp
public string? VersionControl { get; init; }
```

What keeps the game's history, `"versionControl"`: [`ProjectStamp.Git`](abyss.core.projectstamp.md#git), [`ProjectStamp.NoVersionControl`](abyss.core.projectstamp.md#noversioncontrol), or what a newer editor names; null where the file names none, which is Git, the game's folder looked at for a repository.

### OnlineProject

```csharp
public Guid? OnlineProject { get; init; }
```

The online project the game is linked to, `"onlineProject"`: its place on the website, which the services it uses belong to, the same for everyone working on it; null for none.

### Now

```csharp
public static ProjectStamp Now { get; }
```

The stamp of the engine running now, with no game's identity.

## Methods

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/project.json` in its folder.

**Parameters**

- `game`

### AgeOf

```csharp
public static ProjectAge AgeOf(ProjectStamp? stamp)
```

How a project compares with the engine running now.

**Parameters**

- `stamp`: The project's stamp; null for none.

### Read

```csharp
public static ProjectStamp? Read(string game)
```

A game's stamp; null where it has none.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not a stamp this build reads.
- `IOException`: The file is there and cannot be read.

### Write

```csharp
public void Write(string game)
```

Writes the stamp into a game's folder, keeping what the file says that this build does not know.

**Parameters**

- `game`

## Constants

### Git

```csharp
public const string Git = "git"
```

`"versionControl": "git"`: the game's history in Git, as the computer's own `git` keeps it; what a game naming none uses.

### NoVersionControl

```csharp
public const string NoVersionControl = "none"
```

`"versionControl": "none"`: the editor runs no version control for the game.

### FileName

```csharp
public const string FileName = "project.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/project.json"
```

What it is called in a game's folder: `settings/project.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes, and the newest it reads.
