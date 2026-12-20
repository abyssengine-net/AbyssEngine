# SteamPresenceDefinition

Class in `Abyss.Steam`, from `Abyss.Steam`.

A rich presence of the game, as Project Settings \> Steam lists it.

```csharp
public sealed class SteamPresenceDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `AtLevel`, for `SteamPresence.AtLevel`.

### Token

```csharp
public string Token { get; set; }
```

Its token in the game's rich presence localization in Steamworks, `#AtLevel`; blank where that is `#` and its name.
