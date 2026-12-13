# BuildSettings

Class in `Abyss.Core`, from `Abyss.Core`.

What a build makes of a game: its scenes, the first of which it opens, and the ways it is built ([`BuildProfile`](abyss.core.buildprofile.md)), in `settings/build.json` in the game's folder beside its assets. The game's name and window are Player's ([`PlayerSettings`](abyss.core.playersettings.md)).

```csharp
public sealed class BuildSettings
```

## Remarks

It sits beside the assets, not among them: the Project panel does not list it and nothing loads it as an asset; a build copies it into the game's pack, where the player reads it first, as the profile built makes it ([`BuildSettings.For`](abyss.core.buildsettings.md#for)): its scenes, and which profile it is. Each scene is stored by identity as well as path, so a moved or renamed scene stays in the build. It is read and written by hand, like a scene file, since reflection does not survive ahead-of-time compilation and the format outlives the class.

## Properties

### AndroidTracks

```csharp
public static IReadOnlyList<string> AndroidTracks { get; }
```

The Google Play tracks an upload may go to, as Google Play's API names them: `internal` (internal testing), `alpha` (closed testing), `beta` (open testing) and `production`.

### Profiles

```csharp
public List<BuildProfile>? Profiles { get; set; }
```

The ways the game is built, as Build Settings lists them; null where the game has never changed them, and the editor lists one for each platform it knows, so a platform it comes to know later reaches the game too. Written once they change.

### Scenes

```csharp
public List<BuildScene> Scenes { get; }
```

The scenes in the build, in its order: the first ticked is the one the game opens. A profile can have its own ([`BuildProfile.Scenes`](abyss.core.buildprofile.md#scenes)).

### FirstScene

```csharp
public BuildScene? FirstScene { get; }
```

The scene a built game opens: the first one ticked; null for none.

### PackedFor

```csharp
public string? PackedFor { get; set; }
```

The profile a pack's settings were made for, by its id, which a built game reads as its own ([`GameApplication.Profile`](abyss.core.gameapplication.md#profile)); null in a game's folder, where every profile is.

### OnlineProject

```csharp
public Guid? OnlineProject { get; set; }
```

The online project a pack's game is linked to, which a built game hosts through the engine's relay as, and lists its lobbies under; null in a game's folder, whose `settings/project.json` says it.

## Methods

### ScenesOf

```csharp
public IReadOnlyList<BuildScene> ScenesOf(BuildProfile? profile)
```

The scenes a build of `profile` holds, in its order: its own, or the game's; the game's for none.

**Parameters**

- `profile`

### FirstSceneOf

```csharp
public BuildScene? FirstSceneOf(BuildProfile? profile)
```

The scene a build of `profile` opens: the first of its scenes ticked; null for none.

**Parameters**

- `profile`

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps its settings: `settings/build.json` in its folder.

**Parameters**

- `game`: The game's folder, the one its assets are in.

### Read

```csharp
public static BuildSettings Read(string game)
```

A game's settings, from its folder; for a game with none, a build of nothing.

**Parameters**

- `game`: The game's folder, the one its assets are in.

**Exceptions**

- `FormatException`: The file is not settings this build reads.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static BuildSettings Parse(string json)
```

Settings from their text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not settings this build reads, saying why.

### ToJson

```csharp
public string ToJson()
```

The settings as their file holds them: the profiles once they changed, and every scene.

### Write

```csharp
public void Write(string game)
```

Writes the settings into a game's folder, making its settings folder if it has none.

**Parameters**

- `game`: The game's folder, the one its assets are in.

### For

```csharp
public BuildSettings For(BuildProfile? profile)
```

The settings a build of `profile` packs, which its game reads: its scenes, and its id ([`BuildSettings.PackedFor`](abyss.core.buildsettings.md#packedfor)); no profiles, as the game is one of them. The game's scenes for none.

**Parameters**

- `profile`

### Resolved

```csharp
public BuildSettings Resolved(AssetDatabase database)
```

The settings with each scene named by the path it is at now - found by its identity where it was moved - as a build packs them; one that is nowhere keeps the path it had. The profiles are the same ones, their own scenes named so in place.

**Parameters**

- `database`: The game's assets.

## Constants

### FolderName

```csharp
public const string FolderName = "settings"
```

The folder beside the assets a game keeps its settings in.

### FileName

```csharp
public const string FileName = "build.json"
```

The file, under [`BuildSettings.FolderName`](abyss.core.buildsettings.md#foldername).

### PathName

```csharp
public const string PathName = "settings/build.json"
```

What it is called in a game's folder and in its pack: `settings/build.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version this build writes and reads.

### DefaultAndroidTrack

```csharp
public const string DefaultAndroidTrack = "internal"
```

The Google Play track an upload goes to unless a game says: internal testing.
