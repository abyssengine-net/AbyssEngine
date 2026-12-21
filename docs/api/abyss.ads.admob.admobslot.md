# AdMobSlot

Class in `Abyss.Ads.AdMob`, from `Abyss.Ads.AdMob`.

A slot of Project Settings \> Ads by the ad units AdMob made for it, one in each app: a game published on one system alone leaves the other's empty.

```csharp
public sealed class AdMobSlot
```

## Properties

### Slot

```csharp
public AdSlotKey Slot { get; set; }
```

The slot.

### AndroidAdUnitId

```csharp
public string AndroidAdUnitId { get; set; }
```

The ad unit's ID in AdMob, for the game's Android app: `ca-app-pub-1234567890123456/1234567890`; empty where it has none.

### IOSAdUnitId

```csharp
public string IOSAdUnitId { get; set; }
```

The ad unit's ID in AdMob, for the game's iOS app: `ca-app-pub-1234567890123456/1234567890`; empty where it has none.
