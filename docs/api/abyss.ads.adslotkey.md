# AdSlotKey

Record struct in `Abyss.Ads`, from `Abyss.Ads`.

A slot of Project Settings \> Ads as code names it: `AdSlots.ExtraLife`, one of the keys the game's build makes of the list, named by each slot's [`AdSlotDefinition.Name`](abyss.ads.adslotdefinition.md#name).

```csharp
public readonly record struct AdSlotKey
```

## Constructors

### AdSlotKey

```csharp
public AdSlotKey(string Name)
```

A slot of Project Settings \> Ads as code names it: `AdSlots.ExtraLife`, one of the keys the game's build makes of the list, named by each slot's [`AdSlotDefinition.Name`](abyss.ads.adslotdefinition.md#name).

**Parameters**

- `Name`: Its name, as the list has it.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name, as the list has it.

## Methods

### ToString

```csharp
public override string ToString()
```

Its name.
