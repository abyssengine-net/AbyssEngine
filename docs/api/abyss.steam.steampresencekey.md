# SteamPresenceKey

Record struct in `Abyss.Steam`, from `Abyss.Steam`.

A rich presence of Project Settings \> Steam as code names it: `SteamPresence.AtLevel`.

```csharp
public readonly record struct SteamPresenceKey
```

## Constructors

### SteamPresenceKey

```csharp
public SteamPresenceKey(string Name)
```

A rich presence of Project Settings \> Steam as code names it: `SteamPresence.AtLevel`.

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
