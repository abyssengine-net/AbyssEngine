# LeaderboardKey

Record struct in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

A leaderboard of Project Settings \> Leaderboards as code names it: `Leaderboards.BestTime`, one of the keys the game's build makes of the list, named by each leaderboard's [`LeaderboardDefinition.Name`](abyss.leaderboards.leaderboarddefinition.md#name).

```csharp
public readonly record struct LeaderboardKey
```

## Constructors

### LeaderboardKey

```csharp
public LeaderboardKey(string Name)
```

A leaderboard of Project Settings \> Leaderboards as code names it: `Leaderboards.BestTime`, one of the keys the game's build makes of the list, named by each leaderboard's [`LeaderboardDefinition.Name`](abyss.leaderboards.leaderboarddefinition.md#name).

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
