# SteamDlcKey

Record struct in `Abyss.Steam`, from `Abyss.Steam`.

A DLC of Project Settings \> Steam as code names it: `SteamDlc.Soundtrack`.

```csharp
public readonly record struct SteamDlcKey
```

## Constructors

### SteamDlcKey

```csharp
public SteamDlcKey(string Name)
```

A DLC of Project Settings \> Steam as code names it: `SteamDlc.Soundtrack`.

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
