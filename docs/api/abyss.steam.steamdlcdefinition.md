# SteamDlcDefinition

Class in `Abyss.Steam`, from `Abyss.Steam`.

A DLC of the game, as Project Settings \> Steam lists it.

```csharp
public sealed class SteamDlcDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `Soundtrack`, for `SteamDlc.Soundtrack`.

### AppId

```csharp
public uint AppId { get; set; }
```

The DLC's own App ID in Steamworks.
