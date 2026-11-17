# Trigger3D

Record struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A body that went into, came out of or is inside a trigger: [`Physics3D.TriggersEntered`](abyss.physics3d.physics3d.md#triggersentered), [`Physics3D.TriggersExited`](abyss.physics3d.physics3d.md#triggersexited) and [`Physics3D.TriggersStaying`](abyss.physics3d.physics3d.md#triggersstaying).

```csharp
public readonly record struct Trigger3D
```

## Constructors

### Trigger3D

```csharp
public Trigger3D(ulong Trigger, ulong Other, ulong OtherCollider)
```

A body that went into, came out of or is inside a trigger: [`Physics3D.TriggersEntered`](abyss.physics3d.physics3d.md#triggersentered), [`Physics3D.TriggersExited`](abyss.physics3d.physics3d.md#triggersexited) and [`Physics3D.TriggersStaying`](abyss.physics3d.physics3d.md#triggersstaying).

**Parameters**

- `Trigger`: The entity of the trigger: a collider with Is Trigger ticked, on a body or under one, or ground.
- `Other`: The body that went in or came out: an entity with a Rigidbody 3D, or ground.
- `OtherCollider`: The entity of its collider that went in first, or came out last: `Other` itself, or one under it.

## Properties

### Trigger

```csharp
public ulong Trigger { get; init; }
```

The entity of the trigger: a collider with Is Trigger ticked, on a body or under one, or ground.

### Other

```csharp
public ulong Other { get; init; }
```

The body that went in or came out: an entity with a Rigidbody 3D, or ground.

### OtherCollider

```csharp
public ulong OtherCollider { get; init; }
```

The entity of its collider that went in first, or came out last: `Other` itself, or one under it.

## Methods

### Involves

```csharp
public bool Involves(ulong entity)
```

Whether `entity` is the trigger, or the body or the collider that went in.

**Parameters**

- `entity`
