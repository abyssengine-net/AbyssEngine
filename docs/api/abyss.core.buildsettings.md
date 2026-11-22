# BuildSettings

Class in `Abyss.Core`, from `Abyss.Core`.

What a build makes of a game: what it is called, the window it opens, and the scenes in it, the first of which it opens — `settings/build.json` in the game's folder, beside its assets.

```csharp
public sealed class BuildSettings
```

## Remarks

**Beside the assets, not among them:** the Project panel does not list it and nothing loads it as an asset. A build copies it into the game's pack, where the player reads it first.

**Each scene by identity as well as path**, so a scene moved or renamed stays in the build.

Written and read by hand, as a scene file is: reflection does not survive ahead-of-time compilation, and the format outlives the class.

## Properties

### Product

```csharp
public string Product { get; set; }
```

What the game is called: its window's title; empty for its assembly's name.

### Width

```csharp
public int Width { get; set; }
```

How wide its window opens, in logical pixels.

### Height

```csharp
public int Height { get; set; }
```

How tall its window opens, in logical pixels.

### AndroidAppBundle

```csharp
public bool AndroidAppBundle { get; set; }
```

Whether a build for Android makes an App Bundle, `.aab`, the file Google Play takes and makes each phone's app from, rather than an APK a phone installs. Build And Run always makes an APK, to install.

### AndroidTracks

```csharp
public static IReadOnlyList<string> AndroidTracks { get; }
```

The Google Play tracks an upload may go to, as Google Play's API names them: `internal` (internal testing), `alpha` (closed testing), `beta` (open testing) and `production`.

### AndroidUpload

```csharp
public bool AndroidUpload { get; set; }
```

Whether an App Bundle is uploaded to Google Play once it is made, to [`BuildSettings.AndroidTrack`](abyss.core.buildsettings.md#androidtrack), with Player's Google Play key; only with [`BuildSettings.AndroidAppBundle`](abyss.core.buildsettings.md#androidappbundle).

### AndroidTrack

```csharp
public string AndroidTrack { get; set; }
```

The Google Play track an upload goes to, one of [`BuildSettings.AndroidTracks`](abyss.core.buildsettings.md#androidtracks).

### IOSDevice

```csharp
public bool IOSDevice { get; set; }
```

Whether a build for iOS is for an iPhone or an iPad, signed for the developer's team, rather than for the Simulator on this Mac, which needs no team; the Simulator unless a game says.

### IOSAppStore

```csharp
public bool IOSAppStore { get; set; }
```

Whether a build for iOS makes an `.ipa` for App Store Connect, signed for the App Store with the team's Apple Distribution certificate, rather than an app to install. Build And Run always makes an app, for the Simulator or the device as [`BuildSettings.IOSDevice`](abyss.core.buildsettings.md#iosdevice) says.

### IOSUpload

```csharp
public bool IOSUpload { get; set; }
```

Whether a build for App Store Connect is sent there once it is made, with the Apple Account signed in to Xcode, rather than left as an `.ipa` to send; only with [`BuildSettings.IOSAppStore`](abyss.core.buildsettings.md#iosappstore).

### Scenes

```csharp
public List<BuildScene> Scenes { get; }
```

The scenes in the build, in its order: the first ticked is the one the game opens.

### FirstScene

```csharp
public BuildScene? FirstScene { get; }
```

The scene a built game opens: the first one ticked; null for none.

## Methods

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

The settings as their file holds them: only what differs from what a build assumes, and every scene.

### Write

```csharp
public void Write(string game)
```

Writes the settings into a game's folder, making its settings folder if it has none.

**Parameters**

- `game`: The game's folder, the one its assets are in.

### Resolved

```csharp
public BuildSettings Resolved(AssetDatabase database)
```

The settings with each scene named by the path it is at now — found by its identity where it was moved — as a build packs them; one that is nowhere keeps the path it had.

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

The version this build writes, and the newest it reads.

### DefaultWidth

```csharp
public const int DefaultWidth = 1280
```

The width a window opens at when nothing says otherwise.

### DefaultHeight

```csharp
public const int DefaultHeight = 720
```

The height a window opens at when nothing says otherwise.

### DefaultAndroidTrack

```csharp
public const string DefaultAndroidTrack = "internal"
```

The Google Play track an upload goes to unless a game says: internal testing.
