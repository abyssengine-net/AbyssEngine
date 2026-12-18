# AchievementKey

Record struct in `Abyss.Achievements`, from `Abyss.Achievements`.

An achievement of Project Settings \> Achievements as code names it: `Achievements.FirstWin`, one of the keys the game's build makes of the list, named by each achievement's [`AchievementDefinition.Name`](abyss.achievements.achievementdefinition.md#name).

```csharp
public readonly record struct AchievementKey
```

## Constructors

### AchievementKey

```csharp
public AchievementKey(string Name)
```

An achievement of Project Settings \> Achievements as code names it: `Achievements.FirstWin`, one of the keys the game's build makes of the list, named by each achievement's [`AchievementDefinition.Name`](abyss.achievements.achievementdefinition.md#name).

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
