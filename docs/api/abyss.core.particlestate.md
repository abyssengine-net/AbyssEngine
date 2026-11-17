# ParticleState

Record struct in `Abyss.Core`, from `Abyss.Core`.

How a Particle Emitter was as of the last frame.

```csharp
public readonly record struct ParticleState
```

## Constructors

### ParticleState

```csharp
public ParticleState(int Count, bool Playing)
```

How a Particle Emitter was as of the last frame.

**Parameters**

- `Count`: How many particles it had out.
- `Playing`: Whether it was in a cycle, sending particles out.

## Properties

### Count

```csharp
public int Count { get; init; }
```

How many particles it had out.

### Playing

```csharp
public bool Playing { get; init; }
```

Whether it was in a cycle, sending particles out.
