# BuildProfile

Class in `Abyss.Core`, from `Abyss.Core`.

One way a game is built, as Build Settings lists them: a platform, an id its builds' folder and the command line know it by, a name shown, the symbols its C\# is compiled with, for Android and iOS what a build makes and the keys it is signed and published with, and where it says them, scenes of its own and the fields of Player its builds make otherwise. In `settings/build.json` ([`BuildSettings.Profiles`](abyss.core.buildsettings.md#profiles)).

```csharp
public sealed class BuildProfile
```

## Remarks

A platform can have several, one for each store a game is sold in, and none: a game built for no store on Linux need not list Linux. The platform is fixed once a profile is made; the id and the name can change.

## Constructors

### BuildProfile

```csharp
public BuildProfile(string id, string name, string platform)
```

A profile with nothing of its own: no symbols, and what each platform makes unless told.

**Parameters**

- `id`: What it is known by, as [`BuildProfile.IsId`](abyss.core.buildprofile.md#isid) takes: `android-play`.
- `name`: What Build Settings and the toolbar call it: `Google Play`.
- `platform`: What it builds for, as the editor names the platform: `Android`.

**Exceptions**

- `ArgumentException`: The id is not one [`BuildProfile.IsId`](abyss.core.buildprofile.md#isid) takes, or the name or the platform is empty.

## Properties

### Id

```csharp
public string Id { get; set; }
```

What it is known by: the folder its builds go in under `builds`, what `--profile` names, and what the game's package choices and cloud builds say. Lowercase letters, digits and hyphens.

**Exceptions**

- `ArgumentException`: Set to one [`BuildProfile.IsId`](abyss.core.buildprofile.md#isid) does not take.

### Name

```csharp
public string Name { get; set; }
```

What Build Settings and the toolbar call it, any text: `Windows`, `Steam`.

**Exceptions**

- `ArgumentException`: Set to nothing.

### Platform

```csharp
public string Platform { get; }
```

The platform it builds for, as the editor names it: `Windows`, `Android`, `iOS`.

### Defines

```csharp
public List<string> Defines { get; }
```

The symbols the game's C\# and its packages' are compiled with in a build of it, and in the editor while it is the one picked, each as [`BuildProfile.IsDefine`](abyss.core.buildprofile.md#isdefine) takes: `STEAM`.

### Profiler

```csharp
public bool Profiler { get; set; }
```

Whether its builds carry the Profiler, which the editor's Profiler connects to as Build And Run starts the game; without it, nothing of the Profiler is in the build.

### AndroidAppBundle

```csharp
public bool AndroidAppBundle { get; set; }
```

Whether a build for Android makes an App Bundle, `.aab`, the file Google Play takes and makes each phone's app from, rather than an APK a phone installs. Build And Run always makes an APK, to install.

### AndroidUpload

```csharp
public bool AndroidUpload { get; set; }
```

Whether an App Bundle is uploaded to Google Play once it is made, to [`BuildProfile.AndroidTrack`](abyss.core.buildprofile.md#androidtrack), with [`BuildProfile.AndroidGooglePlayKey`](abyss.core.buildprofile.md#androidgoogleplaykey); only with [`BuildProfile.AndroidAppBundle`](abyss.core.buildprofile.md#androidappbundle).

### AndroidTrack

```csharp
public string AndroidTrack { get; set; }
```

The Google Play track an upload goes to, one of [`BuildSettings.AndroidTracks`](abyss.core.buildsettings.md#androidtracks).

### AndroidReleaseKey

```csharp
public bool AndroidReleaseKey { get; set; }
```

Whether a build for Android is signed with the game's own release key, which Google Play takes, rather than the debug key each computer makes, which a phone installs and Play refuses.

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

### IOSDevice

```csharp
public bool IOSDevice { get; set; }
```

Whether a build for iOS is for an iPhone or an iPad, signed for [`BuildProfile.IOSTeam`](abyss.core.buildprofile.md#iosteam), rather than for the Simulator on this Mac, which needs no team; the Simulator unless a game says.

### IOSTeam

```csharp
public string? IOSTeam { get; set; }
```

The Apple Developer team an iOS app for an iPhone or an iPad is signed for: its Team ID, ten letters and digits, as the developer's account's Membership details show it. Null until typed; a build for the Simulator needs none.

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

### MacTeam

```csharp
public string? MacTeam { get; set; }
```

The Apple Developer team a macOS app is signed for: its Team ID, ten letters and digits. Signed with the team's Developer ID Application certificate on the Mac, else its Apple Development one, the app keeps its protected preferences' key in the Keychain from one version to the next; null, or with no certificate of the team, it is signed ad hoc and keeps it in the player's folder.

### MacNotarize

```csharp
public bool MacNotarize { get; set; }
```

Whether a build for macOS is notarized: signed with the team's Developer ID Application certificate under the hardened runtime, sent to Apple's notary service with [`BuildProfile.MacApiKey`](abyss.core.buildprofile.md#macapikey), and its ticket stapled to it, so macOS opens a copy downloaded on another Mac, asking only whether to as for anything downloaded, rather than refusing it. Build And Run never notarizes.

### MacApiKey

```csharp
public string? MacApiKey { get; set; }
```

The App Store Connect API key a macOS app is notarized with: its private key's `.p8` file, a path of the game's folder or a whole one; null for none.

### MacApiKeyId

```csharp
public string? MacApiKeyId { get; set; }
```

The notarizing API key's Key ID, ten letters and digits, as App Store Connect shows it beside the key; null for none.

### MacApiIssuer

```csharp
public string? MacApiIssuer { get; set; }
```

The notarizing API key's Issuer ID, a UUID, as App Store Connect shows it over its keys; null for none.

### IOSAppStore

```csharp
public bool IOSAppStore { get; set; }
```

Whether a build for iOS makes an `.ipa` for App Store Connect, signed for the App Store with the team's Apple Distribution certificate, rather than an app to install. Build And Run always makes an app, for the Simulator or the device as [`BuildProfile.IOSDevice`](abyss.core.buildprofile.md#iosdevice) says.

### IOSUpload

```csharp
public bool IOSUpload { get; set; }
```

Whether a build for App Store Connect is sent there once it is made, with the Apple Account signed in to Xcode, rather than left as an `.ipa` to send; only with [`BuildProfile.IOSAppStore`](abyss.core.buildprofile.md#iosappstore).

### Scenes

```csharp
public List<BuildScene>? Scenes { get; set; }
```

Its own scenes, in their order, the first ticked the one its game opens, in place of the game's ([`BuildSettings.Scenes`](abyss.core.buildsettings.md#scenes)); null for the game's. A list of its own is whole: nothing of the game's is laid under it.

### Player

```csharp
public PlayerOverrides Player { get; private set; }
```

What its builds make of Player otherwise: only the fields it sets, the rest Player's ([`PlayerSettings.For`](abyss.core.playersettings.md#for)).

## Methods

### IsId

```csharp
public static bool IsId(string? id)
```

Whether `id` can be a profile's: a lowercase letter, then lowercase letters, digits and hyphens, at most [`BuildProfile.IdLength`](abyss.core.buildprofile.md#idlength) of them - `win64`, `android-play` - as a folder's name and a command line take it on every system.

**Parameters**

- `id`

### IsDefine

```csharp
public static bool IsDefine(string? symbol)
```

Whether `symbol` can be a symbol C\# is compiled with: a letter or an underscore, then letters, digits and underscores - `STEAM`, `DEMO_BUILD`.

**Parameters**

- `symbol`

### IsAppleTeam

```csharp
public static bool IsAppleTeam(string? team)
```

Whether `team` is a Team ID Apple gives: ten capital letters and digits.

**Parameters**

- `team`

### Copy

```csharp
public BuildProfile Copy(string id, string name)
```

A copy of it under another id and name, for the same platform, with everything else it says.

**Parameters**

- `id`: The copy's id.
- `name`: The copy's name.

### ToString

```csharp
public override string ToString()
```

## Constants

### IdLength

```csharp
public const int IdLength = 64
```

How long an id may be.
