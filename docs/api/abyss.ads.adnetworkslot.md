# AdNetworkSlot

Record in `Abyss.Ads`, from `Abyss.Ads`.

A slot of Project Settings \> Ads as a network is handed it: what code calls it, what it shows and where.

```csharp
public record AdNetworkSlot
```

## Constructors

### AdNetworkSlot

```csharp
public AdNetworkSlot(AdSlotKey Key, AdKind Kind, BannerEdge Edge)
```

A slot of Project Settings \> Ads as a network is handed it: what code calls it, what it shows and where.

**Parameters**

- `Key`: What code calls it, which the network's own settings name its ids by.
- `Kind`: What it shows.
- `Edge`: The edge a banner is shown at.

## Properties

### Key

```csharp
public AdSlotKey Key { get; init; }
```

What code calls it, which the network's own settings name its ids by.

### Kind

```csharp
public AdKind Kind { get; init; }
```

What it shows.

### Edge

```csharp
public BannerEdge Edge { get; init; }
```

The edge a banner is shown at.
