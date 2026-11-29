# UiSettings

Class in `Abyss.Core`, from `Abyss.Core`.

A game's interface as a whole: `settings/ui.json` beside its assets, edited on Project Settings' UI page, with the theme every document is styled by and the screen size documents are laid out for.

```csharp
public sealed class UiSettings
```

## Remarks

The theme is a stylesheet ([`StyleSheetFiles`](abyss.core.stylesheetfiles.md)) under each document's own: colors and fonts set once for the game, which a document's sheets override where they are as specific. It is named by path and identity, so it is found after moving. The reference resolution is the screen a document is laid out for, scaled from there to the real one, matching width at [`UiSettings.MatchHeight`](abyss.core.uisettings.md#matchheight) zero and height at one; game code can change it during play ([`World.SetUiReference`](abyss.core.world.md#setuireference)). A game without `ui.json` has no theme and lays out for 1920 by 1080, matching height.

## Properties

### Theme

```csharp
public string? Theme { get; set; }
```

The theme's path under the asset root; null for none.

### ThemeId

```csharp
public AssetGuid ThemeId { get; set; }
```

The theme's identity, which finds it where it has moved; [`AssetGuid.None`](abyss.core.assetguid.md#none) where it is not known.

### ReferenceWidth

```csharp
public float ReferenceWidth { get; set; }
```

How wide a screen the interface is laid out for, in pixels.

### ReferenceHeight

```csharp
public float ReferenceHeight { get; set; }
```

How high a screen the interface is laid out for, in pixels.

### MatchHeight

```csharp
public float MatchHeight { get; set; }
```

How far towards matching the height it is scaled: zero matches the width, one the height.

### Scaled

```csharp
public bool Scaled { get; set; }
```

Whether it is scaled with the screen at all; off, it is drawn at the window's own scale.

## Methods

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/ui.json` in its folder.

**Parameters**

- `game`

### Read

```csharp
public static UiSettings Read(string game)
```

A game's settings; the defaults for one with no `ui.json`.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not settings this build reads, saying why.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static UiSettings Parse(string json)
```

Settings from their text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not settings this build reads, saying why.

### ThemeJson

```csharp
public string ThemeJson()
```

The theme as the engine is told it: `{"css":"ui/theme.css","guid":"..."}`, or `null` for none.

### ToJson

```csharp
public string ToJson()
```

The settings as their file holds them.

### Write

```csharp
public void Write(string game)
```

Writes the settings into a game's folder.

**Parameters**

- `game`

### Copy

```csharp
public UiSettings Copy()
```

A copy, to change without changing this.

## Constants

### FileName

```csharp
public const string FileName = "ui.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/ui.json"
```

What it is called in a game's folder and in its pack: `settings/ui.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.
