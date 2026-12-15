# WorldParticles

Struct in `Abyss.Core`, from `Abyss.Core`.

Particles as a game controls them from code: an entity's `ParticleEmitter` played, stopped, told to emit, and queried.

```csharp
public readonly struct WorldParticles
```

## Remarks

An emitter plays as its settings say: when play starts if it plays on awake, or when spawned during play, emitting cycle after cycle while it loops. Requests here take effect on the next played frame, in order. In the editor a game's particles move only during play, freeze while paused and vanish at Stop; while editing, the editor previews the selection instead ([`Preview`](abyss.core.worldparticles.md#preview)).

## Constructors

### WorldParticles

```csharp
public WorldParticles(World world)
```

Particles as a game controls them from code: an entity's `ParticleEmitter` played, stopped, told to emit, and queried.

**Parameters**

- `world`: The world they are in.

An emitter plays as its settings say: when play starts if it plays on awake, or when spawned during play, emitting cycle after cycle while it loops. Requests here take effect on the next played frame, in order. In the editor a game's particles move only during play, freeze while paused and vanish at Stop; while editing, the editor previews the selection instead ([`Preview`](abyss.core.worldparticles.md#preview)).

## Properties

### PreviewState

```csharp
public ParticlePreviewState PreviewState { get; }
```

How what the editor plays was as of the last frame; see [`Preview`](abyss.core.worldparticles.md#preview).

## Methods

### Play

```csharp
public void Play(ulong entity)
```

Starts the emitter on an entity on a cycle, unless it is in one.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity, or the world has no particles.

### Stop

```csharp
public void Stop(ulong entity, bool clear = false)
```

Stops the emitter on an entity sending particles out; those out live out their lives, or, with `clear`, go at once.

**Parameters**

- `entity`
- `clear`

**Exceptions**

- `AbyssException`: The id packs no entity, or the world has no particles.

### Emit

```csharp
public void Emit(ulong entity, int count)
```

Sends `count` particles out of the emitter on an entity at once, playing or not, as far as its most allows.

**Parameters**

- `entity`
- `count`

**Exceptions**

- `ArgumentOutOfRangeException`: `count` is below zero.
- `AbyssException`: The id packs no entity, or the world has no particles.

### StateOf

```csharp
public ParticleState StateOf(ulong entity)
```

How the emitter on an entity was as of the last frame: none out and not playing for one that has not moved yet.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity.

### Preview

```csharp
public void Preview(IReadOnlyList<ulong> picked, bool paused)
```

Has the editor play the emitters on and under `picked` while the game is edited, each from its start whatever its Play On Awake says, held where they are while `paused`: from their start as what is picked changes, and none for none. What a game's code asks is not done meanwhile.

**Parameters**

- `picked`
- `paused`

**Exceptions**

- `AbyssException`: An id packs no entity.

### RestartPreview

```csharp
public void RestartPreview()
```

Starts what the editor plays again from nothing on the next frame; see [`Preview`](abyss.core.worldparticles.md#preview).

### SubEmitters

```csharp
public IReadOnlyList<ParticleSubEmitter> SubEmitters(ulong entity)
```

The sub-emitters of the emitter on `entity`, in the order they are under it: each emitter under it with a Sub Emitter module whose nearest emitter above is it, as the engine fires them. None where it carries no emitter.

**Parameters**

- `entity`

### Read

```csharp
public int Read(ulong entity, Span<Particle> into)
```

Reads the particles of the emitter on an entity as of the last frame into `into`, in the world, as many as it holds: how many there are, which may be more. None for an emitter with none out.

**Parameters**

- `entity`
- `into`

**Exceptions**

- `AbyssException`: The id packs no entity.

### Read

```csharp
public Particle[] Read(ulong entity)
```

The particles of the emitter on an entity as of the last frame, in the world; none for an emitter with none out.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity.
