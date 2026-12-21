# AdSlotDefinition

Class in `Abyss.Ads`, from `Abyss.Ads`.

A place the game shows ads, as Project Settings \> Ads lists it.

```csharp
public sealed class AdSlotDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `ExtraLife`, for `AdSlots.ExtraLife`.

### Kind

```csharp
public AdKind Kind { get; set; }
```

What it shows.

### Edge

```csharp
public BannerEdge Edge { get; set; }
```

The edge a banner is shown at; a full-screen ad takes the whole screen.
