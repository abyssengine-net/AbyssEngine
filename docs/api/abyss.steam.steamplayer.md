# SteamPlayer

Record struct in `Abyss.Steam`, from `Abyss.Steam`.

The player on Steam.

```csharp
public readonly record struct SteamPlayer
```

## Constructors

### SteamPlayer

```csharp
public SteamPlayer(ulong Id, string Name)
```

The player on Steam.

**Parameters**

- `Id`: Their Steam ID, the same in every game.
- `Name`: Their name on Steam, which they can change.

## Properties

### Id

```csharp
public ulong Id { get; init; }
```

Their Steam ID, the same in every game.

### Name

```csharp
public string Name { get; init; }
```

Their name on Steam, which they can change.
