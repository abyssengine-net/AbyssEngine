# StructuralAccess

Struct in `Abyss.Core`, from `Abyss.Core`.

What a system is allowed to change about the shape of the world.

```csharp
public readonly struct StructuralAccess
```

## Remarks

Apart from the query terms, so a system spawning projectiles does not conflict with every reader of their components. No part of the conflict analysis, as commands apply after the frame in schedule order; it keeps a system from changing what queries an entity matches without naming the components. Declaring nothing ([`StructuralAccess.None`](abyss.core.structuralaccess.md#none)) records nothing; [`StructuralAccess.Everything`](abyss.core.structuralaccess.md#everything) is the escape.

## Properties

### None

```csharp
public static StructuralAccess None { get; }
```

Declares no structural change at all. The default.

### Everything

```csharp
public static StructuralAccess Everything { get; }
```

Declares that anything goes, for a system whose restructuring cannot be enumerated: an escape seen at the call site.

### AndDespawn

```csharp
public StructuralAccess AndDespawn { get; }
```

The same declaration, also permitting despawns, which name no archetype.

### AndReparent

```csharp
public StructuralAccess AndReparent { get; }
```

The same declaration, also permitting parenting and unparenting.

### AndSetMesh

```csharp
public StructuralAccess AndSetMesh { get; }
```

The same declaration, also permitting entities to be given a mesh, whose components hold asset handles no archetype names.

### AndSetMaterial

```csharp
public StructuralAccess AndSetMaterial { get; }
```

The same declaration, also permitting entities to be given a material of their own, as a copy of one is for ([`CommandBuffer.SetMaterial`](abyss.core.commandbuffer.md#setmaterial)).

### AndSetScene

```csharp
public StructuralAccess AndSetScene { get; }
```

The same declaration, also permitting entities to be put in a scene or taken out of one, a component no archetype names: spawning into a scene needs it too ([`CommandBuffer.Spawn`](abyss.core.commandbuffer.md#spawn-1)).

### AndInstantiate

```csharp
public StructuralAccess AndInstantiate { get; }
```

The same declaration, also permitting instances of prefabs to be made, of whatever the prefab is made of ([`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate)).

### AndAnimate

```csharp
public StructuralAccess AndAnimate { get; }
```

The same declaration, also permitting clips to be played and stopped, on Bevy's player, which no archetype names ([`CommandBuffer.Play`](abyss.core.commandbuffer.md#play)).

### AndSetName

```csharp
public StructuralAccess AndSetName { get; }
```

The same declaration, also permitting entities to be named or their names taken away: Bevy's `Name`, which moves an entity between archetypes ([`SetName`](abyss.core.commandbuffer.md#setname)).

## Methods

### Using

```csharp
public static StructuralAccess Using(params ReadOnlySpan<Archetype> archetypes)
```

Declares that the system may spawn, add, or remove these archetypes.

**Parameters**

- `archetypes`
