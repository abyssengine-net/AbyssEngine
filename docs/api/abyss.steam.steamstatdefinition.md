# SteamStatDefinition

Class in `Abyss.Steam`, from `Abyss.Steam`.

A stat of the game, as Project Settings \> Steam lists it.

```csharp
public sealed class SteamStatDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `Kills`, for `SteamStats.Kills`.

### ApiName

```csharp
public string ApiName { get; set; }
```

What Steamworks calls it, its API Name: `NumWins`.

### Kind

```csharp
public SteamStatKind Kind { get; set; }
```

What it counts, its Type in Steamworks.
