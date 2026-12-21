# AdNetworkSetup

Record in `Abyss.Ads`, from `Abyss.Ads`.

What a network is started with: Project Settings \> Ads.

```csharp
public record AdNetworkSetup
```

## Constructors

### AdNetworkSetup

```csharp
public AdNetworkSetup(IReadOnlyList<AdNetworkSlot> Slots, bool MadeForChildren)
```

What a network is started with: Project Settings \> Ads.

**Parameters**

- `Slots`: The slots, those with a name.
- `MadeForChildren`: Whether the game is made for children, which the network is to tell its ads: only ads fit for them.

## Properties

### Slots

```csharp
public IReadOnlyList<AdNetworkSlot> Slots { get; init; }
```

The slots, those with a name.

### MadeForChildren

```csharp
public bool MadeForChildren { get; init; }
```

Whether the game is made for children, which the network is to tell its ads: only ads fit for them.
