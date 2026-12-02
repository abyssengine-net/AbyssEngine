# RewardKey

Record struct in `Abyss.Purchases`, from `Abyss.Purchases`.

A reward of Project Settings \> Purchases as code names it: `Rewards.Gems`, one of the keys the game's build makes of the list, named by each reward's [`RewardDefinition.Name`](abyss.purchases.rewarddefinition.md#name).

```csharp
public readonly record struct RewardKey
```

## Constructors

### RewardKey

```csharp
public RewardKey(string Name)
```

A reward of Project Settings \> Purchases as code names it: `Rewards.Gems`, one of the keys the game's build makes of the list, named by each reward's [`RewardDefinition.Name`](abyss.purchases.rewarddefinition.md#name).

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
