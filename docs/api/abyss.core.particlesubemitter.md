# ParticleSubEmitter

Record struct in `Abyss.Core`, from `Abyss.Core`.

A sub-emitter of an emitter's: the entity it is on, and what fires it; see [`WorldParticles.SubEmitters`](abyss.core.worldparticles.md#subemitters).

```csharp
public readonly record struct ParticleSubEmitter
```

## Constructors

### ParticleSubEmitter

```csharp
public ParticleSubEmitter(ulong Entity, SubEmitterTrigger Trigger)
```

A sub-emitter of an emitter's: the entity it is on, and what fires it; see [`WorldParticles.SubEmitters`](abyss.core.worldparticles.md#subemitters).

**Parameters**

- `Entity`: The entity its Particle Emitter is on.
- `Trigger`: What its parent's particles do that fires it.

## Properties

### Entity

```csharp
public ulong Entity { get; init; }
```

The entity its Particle Emitter is on.

### Trigger

```csharp
public SubEmitterTrigger Trigger { get; init; }
```

What its parent's particles do that fires it.
