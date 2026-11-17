# ParticleColliderProvider

Record struct in `Abyss.Core`, from `Abyss.Core`.

A physics package registered as a provider of particle colliders: its id, its package's, the name it is shown by, and whether it is 2D.

```csharp
public readonly record struct ParticleColliderProvider
```

## Constructors

### ParticleColliderProvider

```csharp
public ParticleColliderProvider(string Id, string Name, bool Flat)
```

A physics package registered as a provider of particle colliders: its id, its package's, the name it is shown by, and whether it is 2D.

**Parameters**

- `Id`: Its stable id: its package's.
- `Name`: What it is shown as.
- `Flat`: Whether it is 2D, met by emitters drawn flat on Auto.

## Properties

### Id

```csharp
public string Id { get; init; }
```

Its stable id: its package's.

### Name

```csharp
public string Name { get; init; }
```

What it is shown as.

### Flat

```csharp
public bool Flat { get; init; }
```

Whether it is 2D, met by emitters drawn flat on Auto.
