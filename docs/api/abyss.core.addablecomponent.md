# AddableComponent

Record struct in `Abyss.Core`, from `Abyss.Core`.

A component that could be added to an entity, as the Add Component list shows it.

```csharp
public readonly record struct AddableComponent
```

## Constructors

### AddableComponent

```csharp
public AddableComponent(string Name, string Module)
```

A component that could be added to an entity, as the Add Component list shows it.

**Parameters**

- `Name`: The name that finds it again, which is what [`World.ComponentByName`](abyss.core.world.md#componentbyname) takes.
- `Module`: The crate it comes from — `bevy_light` — or `game` for one declared from C\#.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The name that finds it again, which is what [`World.ComponentByName`](abyss.core.world.md#componentbyname) takes.

### Module

```csharp
public string Module { get; init; }
```

The crate it comes from — `bevy_light` — or `game` for one declared from C\#.
