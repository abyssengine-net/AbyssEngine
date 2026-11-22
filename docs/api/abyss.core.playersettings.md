# PlayerSettings

Class in `Abyss.Core`, from `Abyss.Core`.

What a built game is, to a player and to the platform: Player in Project Settings, `settings/player.json` beside the game's assets.

```csharp
public sealed class PlayerSettings
```

## Remarks

The company, product name and version, and on Windows the executable's description and copyright, which follow the product name and company unless written (null here). The icon: a PNG from the assets made into every size an executable carries, on Windows each size its own image under Override for Windows. The window: windowed or borderless, its size, and whether it resizes. What each platform knows it by: a Mac and an iOS bundle identifier, an Android package name, and a phone's orientation.

A game with no `player.json` takes its name and window from `settings/build.json`, which held them first; writing Player takes them out of it.

## Properties

### WindowsIconSizes

```csharp
public static IReadOnlyList<int> WindowsIconSizes { get; }
```

The sizes a Windows executable carries its icon at, the largest first: what Explorer, the taskbar and the title bar ask for.

### Company

```csharp
public string Company { get; set; }
```

Who makes the game.

### Product

```csharp
public string Product { get; set; }
```

What the game is called: its window's title and its executable's name; empty for the game's folder's.

### Version

```csharp
public string Version { get; set; }
```

Its version, `major.minor.patch`.

### Icon

```csharp
public SettingsImage? Icon { get; set; }
```

Its icon, a PNG from the assets; null for the platform's own.

### Fullscreen

```csharp
public FullscreenMode Fullscreen { get; set; }
```

How its window fills the screen.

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

### Resizable

```csharp
public bool Resizable { get; set; }
```

Whether a player can resize its window.

### Description

```csharp
public string? Description { get; set; }
```

The executable's description on Windows; null to follow [`PlayerSettings.Product`](abyss.core.playersettings.md#product).

### Copyright

```csharp
public string? Copyright { get; set; }
```

The executable's copyright on Windows; null for "© year" and [`PlayerSettings.Company`](abyss.core.playersettings.md#company).

### OverrideWindowsIcons

```csharp
public bool OverrideWindowsIcons { get; set; }
```

Whether the Windows executable's icon sizes may each be given an image of their own: Override for Windows.

### Identifier

```csharp
public string? Identifier { get; set; }
```

What every platform that knows an app by a name of its own knows the game by, unless its own section gives another: a domain its maker owns, reversed, and the game, `net.example.game`. Null until typed: none is made up, as one made from the company's name would name a domain nobody may own.

### MacBundleIdentifier

```csharp
public string? MacBundleIdentifier { get; set; }
```

The Mac app's bundle identifier, which macOS knows it by — its settings, its place in the Dock, its permissions: a domain its maker owns, reversed, and the game, `net.example.game`, letters, digits and hyphens between dots. Null to follow [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier), and a macOS build asks for one where neither is typed.

### MacIcon

```csharp
public IconLayers MacIcon { get; set; }
```

The Mac app's icon in layers, on Apple's plate; none set for the Default Icon filling it. See [`IconLayers`](abyss.core.iconlayers.md).

### AndroidIcon

```csharp
public IconLayers AndroidIcon { get; set; }
```

The Android app's adaptive icon in layers; none set for the Default Icon filling the launcher's shape. See [`IconLayers`](abyss.core.iconlayers.md).

### AndroidPackage

```csharp
public string? AndroidPackage { get; set; }
```

The Android app's package name, which Android and Google Play know it by (its data, updates and store page): a reversed domain and the game, `net.example.game`, each part a letter then letters, digits and underscores. Null to follow [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier); an Android build asks for one where neither is typed. Google Play never lets an app change it.

### IOSBundleIdentifier

```csharp
public string? IOSBundleIdentifier { get; set; }
```

The iOS app's bundle identifier, which iOS and the App Store know it by — its data, its updates, its store page: a reversed domain and the game, `net.example.game`, letters, digits and hyphens between dots. Null to follow [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier), and an iOS build asks for one where neither is typed.

### EffectiveIOSBundleIdentifier

```csharp
public string? EffectiveIOSBundleIdentifier { get; }
```

The bundle identifier an iOS app is built with: [`PlayerSettings.IOSBundleIdentifier`](abyss.core.playersettings.md#iosbundleidentifier), or [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier); null for neither.

### IOSOrientation

```csharp
public ScreenOrientation IOSOrientation { get; set; }
```

Which way the game is held on an iPhone or an iPad; on its side unless a game says otherwise.

### IOSStatusBarHidden

```csharp
public bool IOSStatusBarHidden { get; set; }
```

Whether iOS's status bar, the time and the battery, is hidden over the game; hidden unless a game says otherwise.

### IOSTeam

```csharp
public string? IOSTeam { get; set; }
```

The Apple Developer team an iOS app for an iPhone or an iPad is signed for: its Team ID, ten letters and digits, as the developer's account's Membership details show it. Null until typed; a build for the Simulator needs none.

### IOSBuildNumber

```csharp
public int? IOSBuildNumber { get; set; }
```

The iOS app's build number, `CFBundleVersion`, which App Store Connect tells one upload of a [`PlayerSettings.Version`](abyss.core.playersettings.md#version) from another by and takes once only; players see the Version. The editor raises it by one after each upload. Null for 1.

### IOSApiKey

```csharp
public string? IOSApiKey { get; set; }
```

The App Store Connect API key an iOS app is signed and sent to App Store Connect with, in place of an Apple Account signed in to Xcode: its private key's `.p8` file, a path of the game's folder or a whole one; null for none. Cloud builds have it from the online project's secrets.

### IOSApiKeyId

```csharp
public string? IOSApiKeyId { get; set; }
```

The API key's Key ID, ten letters and digits, as App Store Connect shows it beside the key; null for none.

### IOSApiIssuer

```csharp
public string? IOSApiIssuer { get; set; }
```

The API key's Issuer ID, a UUID, as App Store Connect shows it over its keys; null for none.

### EffectiveIOSBuildNumber

```csharp
public int EffectiveIOSBuildNumber { get; }
```

The build number an iOS app is built with: [`PlayerSettings.IOSBuildNumber`](abyss.core.playersettings.md#iosbuildnumber), or 1.

### IOSIcon

```csharp
public IconLayers IOSIcon { get; set; }
```

The iOS app's icon in layers, filling the square iOS rounds; none set for the Default Icon filling it. See [`IconLayers`](abyss.core.iconlayers.md).

### EffectiveMacBundleIdentifier

```csharp
public string? EffectiveMacBundleIdentifier { get; }
```

The bundle identifier a Mac app is built with: [`PlayerSettings.MacBundleIdentifier`](abyss.core.playersettings.md#macbundleidentifier), or [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier); null for neither.

### EffectiveAndroidPackage

```csharp
public string? EffectiveAndroidPackage { get; }
```

The package name an Android app is built with: [`PlayerSettings.AndroidPackage`](abyss.core.playersettings.md#androidpackage), or [`PlayerSettings.Identifier`](abyss.core.playersettings.md#identifier); null for neither.

### AndroidVersionCode

```csharp
public int? AndroidVersionCode { get; set; }
```

The Android app's version code, which Google Play tells one upload from another by, each larger than the last; players see [`PlayerSettings.Version`](abyss.core.playersettings.md#version). Null to follow the Version ([`PlayerSettings.VersionCodeOf`](abyss.core.playersettings.md#versioncodeof)).

### EffectiveAndroidVersionCode

```csharp
public int? EffectiveAndroidVersionCode { get; }
```

The version code an Android app is built with: [`PlayerSettings.AndroidVersionCode`](abyss.core.playersettings.md#androidversioncode), or worked out of [`PlayerSettings.Version`](abyss.core.playersettings.md#version); null where neither gives one.

### AndroidReleaseKey

```csharp
public bool AndroidReleaseKey { get; set; }
```

Whether an Android build is signed with the game's own release key, which Google Play takes, rather than the debug key each computer makes, which a phone installs and Play refuses.

### AndroidKeystore

```csharp
public string? AndroidKeystore { get; set; }
```

The keystore the release key is in: a path of the game's folder, `keys/orbit.keystore`, or a whole one; null for none chosen. Its passwords are never written here.

### AndroidKeyAlias

```csharp
public string? AndroidKeyAlias { get; set; }
```

The release key's alias in the keystore; null for none chosen.

### AndroidGooglePlayKey

```csharp
public string? AndroidGooglePlayKey { get; set; }
```

The key of the Google Play service account an App Bundle is uploaded with: its JSON file, a path of the game's folder or a whole one; null for none. Cloud builds have it from the online project's secrets.

### AndroidOrientation

```csharp
public ScreenOrientation AndroidOrientation { get; set; }
```

Which way the game is held on an Android phone or tablet; on its side unless a game says otherwise.

### AndroidFullscreen

```csharp
public bool AndroidFullscreen { get; set; }
```

Whether the game has the whole of an Android device's screen, its status and navigation bars hidden until a swipe from an edge shows them for a moment; on unless a game says otherwise.

### AndroidMsaa

```csharp
public int AndroidMsaa { get; set; }
```

How many samples a camera draws with on Android where it says none of its own: 1 for no MSAA, unless a game says otherwise, or 2, 4 or 8. A phone's GPU pays for MSAA in every pass Bevy draws a picture in; see [`RenderSetup.CameraMsaa`](abyss.core.rendersetup.md#cameramsaa).

### AndroidX64

```csharp
public bool AndroidX64 { get; set; }
```

Whether an Android build is made for x86-64 as well as for 64-bit ARM: for Chromebooks and the emulator on a PC, which run no ARM app at full speed, at the cost of compiling the game twice and an app about twice the size. Off unless a game says otherwise.

### ThirdPartyNotices

```csharp
public bool ThirdPartyNotices { get; set; }
```

Whether a build writes `THIRD-PARTY-NOTICES.txt` beside the executable: the licenses of the code it carries, which most of them ask to go with it. On unless a game says otherwise.

### Optimize

```csharp
public BuildOptimization Optimize { get; set; }
```

What its executable is compiled for; Speed unless a game says otherwise.

### CultureData

```csharp
public bool CultureData { get; set; }
```

Whether its executable carries .NET's culture data: dates, numbers and text compared and cased as each language has them, which on Linux .NET reads from ICU, a library not every machine has. Off unless a game says otherwise: every culture the invariant one, and the game starts wherever it is copied.

### WebPage

```csharp
public WebPage WebPage { get; set; }
```

The page a web build plays the game on; Branded unless a game says otherwise.

### WebBackground

```csharp
public string WebBackground { get; set; }
```

The page's background, `#rrggbb`, behind its icon and name and round the game's box.

### WebAccent

```csharp
public string WebAccent { get; set; }
```

The page's accent, `#rrggbb`: its bar and its buttons.

### WebBadge

```csharp
public bool WebBadge { get; set; }
```

Whether the Branded and Framed pages say the game was made with the engine; on unless a game says otherwise.

### WindowsIcons

```csharp
public Dictionary<int, SettingsImage> WindowsIcons { get; }
```

The images given to the Windows executable's sizes, by size: each used as it is in place of one made from [`PlayerSettings.Icon`](abyss.core.playersettings.md#icon).

### FileVersion

```csharp
public IReadOnlyList<int> FileVersion { get; }
```

The version as Windows' four numbers, `0.1.0` as 0, 1, 0, 0; what is not a number counts as nothing.

## Methods

### IsIOSBuildNumber

```csharp
public static bool IsIOSBuildNumber(int number)
```

Whether App Store Connect takes `number` as an iOS app's build number: a whole number from 1.

**Parameters**

- `number`

### IsAppleTeam

```csharp
public static bool IsAppleTeam(string? team)
```

Whether `team` is a Team ID Apple gives: ten capital letters and digits.

**Parameters**

- `team`

### VersionCodeOf

```csharp
public static int? VersionCodeOf(string version)
```

The version code worked out of a version, its major times 10000, its minor times 100 and its patch, so that it rises as the version does: 10203 for 1.2.3. Null where a minor or a patch of 100 or more would not keep it rising, or the number is not one Google Play takes.

**Parameters**

- `version`

### IsAndroidVersionCode

```csharp
public static bool IsAndroidVersionCode(int code)
```

Whether Google Play takes a version code: a whole number from 1 to [`PlayerSettings.MaxAndroidVersionCode`](abyss.core.playersettings.md#maxandroidversioncode).

**Parameters**

- `code`

### NameOf

```csharp
public static string NameOf(WebPage page)
```

What a page is called in the file and by the build: `minimal`, `branded`, `framed`, `click`, `own`.

**Parameters**

- `page`

### NameOf

```csharp
public static string NameOf(ScreenOrientation orientation)
```

What an orientation is called in the file: `landscape`, `portrait`, `auto`.

**Parameters**

- `orientation`

### IsMsaa

```csharp
public static bool IsMsaa(int samples)
```

Whether `samples` is a number of samples a camera draws with: 1 for none, 2, 4 or 8.

**Parameters**

- `samples`

### IsAndroidPackage

```csharp
public static bool IsAndroidPackage(string? name)
```

Whether `name` is a package name Android takes: two parts or more between dots, each a letter and then letters, digits and underscores.

**Parameters**

- `name`

### IsBundleIdentifier

```csharp
public static bool IsBundleIdentifier(string? name)
```

Whether `name` is a bundle identifier Apple takes: parts between dots, each of letters, digits and hyphens.

**Parameters**

- `name`

### IsWebColor

```csharp
public static bool IsWebColor(string? color)
```

Whether `color` is one a page takes: `#rrggbb`.

**Parameters**

- `color`

### ProductOr

```csharp
public string ProductOr(string fallback)
```

What the game is called, its folder's name where Player does not say.

**Parameters**

- `fallback`: What to call it otherwise: the game's folder's name, or its assembly's.

### DescriptionOr

```csharp
public string DescriptionOr(string fallback)
```

The description the executable is given: [`PlayerSettings.Description`](abyss.core.playersettings.md#description), or the product's name.

**Parameters**

- `fallback`

### CopyrightFor

```csharp
public string CopyrightFor(int year)
```

The copyright the executable is given: [`PlayerSettings.Copyright`](abyss.core.playersettings.md#copyright), or "© year" and the company; empty with no company.

**Parameters**

- `year`: The year it says, the build's.

### WindowsIconFor

```csharp
public SettingsImage? WindowsIconFor(int size)
```

The image a Windows icon size is made from: its own where Override for Windows gives it one, the default icon otherwise; null for none.

**Parameters**

- `size`

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/player.json` in its folder.

**Parameters**

- `game`

### Read

```csharp
public static PlayerSettings Read(string game)
```

A game's Player; for one with no `player.json`, what a build assumes.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: A file is not settings this build reads.
- `IOException`: A file is there and cannot be read.

### Parse

```csharp
public static PlayerSettings Parse(string json)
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

The settings as their file holds them: only what differs from what a game starts with.

### Write

```csharp
public void Write(string game)
```

Writes Player into a game's folder, making its settings folder if it has none.

**Parameters**

- `game`

### Resolved

```csharp
public PlayerSettings Resolved(AssetDatabase database)
```

The settings with each image named by the path it is at now — found by its identity where it was moved — and given the identity of the file at its path where it had none.

**Parameters**

- `database`

### Copy

```csharp
public PlayerSettings Copy()
```

A copy, to change without changing this.

## Constants

### FileName

```csharp
public const string FileName = "player.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/player.json"
```

What it is called in a game's folder and in its pack: `settings/player.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.

### DefaultVersion

```csharp
public const string DefaultVersion = "0.1.0"
```

The version a game starts at.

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

### MaxAndroidVersionCode

```csharp
public const int MaxAndroidVersionCode = 2100000000
```

The largest version code Google Play takes.

### DefaultWebBackground

```csharp
public const string DefaultWebBackground = "#14121a"
```

The background of a new game's page for the web, a dark plum.

### DefaultWebAccent

```csharp
public const string DefaultWebAccent = "#8b6cf0"
```

The accent of a new game's page for the web, its bar and buttons, a violet.
