# SteamStatKey

Record struct in `Abyss.Steam`, from `Abyss.Steam`.

A stat of Project Settings \> Steam as code names it: `SteamStats.Kills`.

```csharp
public readonly record struct SteamStatKey
```

## Constructors

### SteamStatKey

```csharp
public SteamStatKey(string Name)
```

A stat of Project Settings \> Steam as code names it: `SteamStats.Kills`.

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
