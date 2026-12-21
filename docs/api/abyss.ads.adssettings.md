# AdsSettings

Class in `Abyss.Ads`, from `Abyss.Ads`.

Where the game shows ads, Project Settings \> Ads: each place a slot, named for code and of a kind, and how the player's consent is asked. Kept in `settings/ads.json`, which a built game carries.

```csharp
public sealed class AdsSettings
```

## Remarks

Nothing here belongs to one network. A network's own package keeps what only it needs on a page of its own, such as the id each slot has in its console.

## Properties

### Slots

```csharp
public List<AdSlotDefinition> Slots { get; set; }
```

The slots, each a key of `AdSlots` in the game's code.

### AskConsentAtStart

```csharp
public bool AskConsentAtStart { get; set; }
```

Whether the player is asked for consent as the game starts, where the law needs it: what [`Ads.AskConsent`](abyss.ads.ads.md#askconsent) does. Off, the game asks it itself, and nothing is loaded before where consent is needed.

### MadeForChildren

```csharp
public bool MadeForChildren { get; set; }
```

Whether the game is made for children: every network is told so, and shows only ads fit for them, as Google Play's Families policy and the US's COPPA ask of a game for children.

## Methods

### Of

```csharp
public AdSlotDefinition? Of(AdSlotKey slot)
```

The slot named `slot`, or null where none is.

**Parameters**

- `slot`
