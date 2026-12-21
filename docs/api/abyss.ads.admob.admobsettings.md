# AdMobSettings

Class in `Abyss.Ads.AdMob`, from `Abyss.Ads.AdMob`.

What only AdMob needs to show the slots of Project Settings \> Ads: Project Settings \> Ads \> AdMob, kept in `settings/ads-admob.json`, which a built game carries.

```csharp
public sealed class AdMobSettings
```

## Remarks

With [`AdMobSettings.TestAds`](abyss.ads.admob.admobsettings.md#testads) on, as it starts, the game shows Google's test ads through Google's demo ad units, whatever [`AdMobSettings.Slots`](abyss.ads.admob.admobsettings.md#slots) lists: they earn nothing and are safe to click, where clicking the game's own ads can get an AdMob account closed.

## Properties

### TestAds

```csharp
public bool TestAds { get; set; }
```

Whether the game shows Google's test ads, through Google's demo ad units, in place of its own: on until the game is published. A built game says so in its log while it is on.

### AndroidAppId

```csharp
public string AndroidAppId { get; set; }
```

The app ID AdMob made for the game's Android app, on its App settings page: `ca-app-pub-1234567890123456~1234567890`. Google's demo app ID until the game has its own, for Test Ads. A build for Android puts it in the app's manifest.

### IOSAppId

```csharp
public string IOSAppId { get; set; }
```

The app ID AdMob made for the game's iOS app, on its App settings page: `ca-app-pub-1234567890123456~1234567890`. Google's demo app ID until the game has its own, for Test Ads. A build for iOS puts it in the app's `Info.plist`.

### TrackingReason

```csharp
public string TrackingReason { get; set; }
```

Why the game asks to track the player, which iOS shows in its tracking prompt (`NSUserTrackingUsageDescription`): the prompt lets ads be picked for the player across apps.

### Slots

```csharp
public List<AdMobSlot> Slots { get; set; }
```

The ad units AdMob made for each slot of Project Settings \> Ads, which the game shows once Test Ads is off.
