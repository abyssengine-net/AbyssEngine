# SystemContext

Struct in `Abyss.Core`, from `Abyss.Core`.

What a system body receives when it runs: a `ref struct`, as its [`SystemContext.Chunks`](abyss.core.systemcontext.md#chunks)' pointers last only for the call.

```csharp
public readonly ref struct SystemContext
```

## Properties

### Commands

```csharp
public CommandBuffer Commands { get; }
```

Records entities to create or remove, applied after the frame, as spawning now would invalidate the spans this system iterates. Each system's own, so recording needs no locking. Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel): record after it.

### Assets

```csharp
public AssetAccess Assets { get; }
```

The world's assets, to load, make, copy, change and let go of while the system runs, at once, as an asset is in no table a chunk points into: a copy's id is there on the next line, and giving it to an entity is a command. Safe from systems running in parallel, under the world's asset lock.

```csharp
MaterialId mine = context.Assets.CopyMaterial(context.Assets.MaterialOf(entity)!.Value);
context.Assets.UpdateMaterial(mine, MaterialSpec.Colored(new Color(1f, 0.2f, 0.2f)));
context.Commands.SetMaterial(entity, mine);
context.Assets.Release(mine);   // the entity keeps it, and it goes when the entity does
```

### Scenes

```csharp
public SceneAccess Scenes { get; }
```

The world's scenes, to load and unload a slice at a time while the game plays ([`SceneAccess`](abyss.core.sceneaccess.md)): asked now and done between frames, so safe from systems running in parallel.

### Services

```csharp
public Services Services { get; }
```

The objects the game keeps that are no data of the ECS's, by their type; see [`Services`](abyss.core.services.md).

### Input

```csharp
public PlayerInput Input { get; }
```

Player zero's input actions this frame: `context.Input.Pressed("Jump")`, `context.Input.Vector("Move")` ([`PlayerInput`](abyss.core.playerinput.md)), read once a frame, so the same for every system and safe in parallel. Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel): ask before it.

### Network

```csharp
public GameNetwork Network { get; }
```

The game's network: what players sent the server, `context.Network.Server.Received<Chat>()`, what the server sent this player, and what to send ([`GameNetwork`](abyss.core.gamenetwork.md)). Not in a parallel system, as what a system sends is the frame's: send from one that is not.

### Localization

```csharp
public Localization Localization { get; }
```

The game's strings in the player's language, and its languages: `context.Localization.Text(Strings.Hud.Coins(coins))` ([`Localization`](abyss.core.localization.md)). Safe in parallel; not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel): ask before it.

### Gizmos

```csharp
public Gizmos Gizmos { get; }
```

What this system draws lines with over the editor's Scene panel; see [`Gizmos`](abyss.core.gizmos.md). Its own, as [`SystemContext.Commands`](abyss.core.systemcontext.md#commands) is, and kept only in the editor: in a game on its own every call returns at once. Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel): draw after it.

### Selection

```csharp
public EditorSelection Selection { get; }
```

What the editor has picked, for drawing more for it; empty in a game on its own. See [`EditorSelection`](abyss.core.editorselection.md).

### Chunks

```csharp
public ChunkCollection Chunks { get; }
```

The chunks matching this system's query, already resolved; inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel), the slice alone.

### DeltaTime

```csharp
public float DeltaTime { get; }
```

Seconds since the previous frame.

### Frame

```csharp
public long Frame { get; }
```

Monotonic frame counter, starting at zero.

### ResourceCount

```csharp
public int ResourceCount { get; }
```

Number of resources this system declared.

## Methods

### InputOf

```csharp
public PlayerInput InputOf(int player)
```

A player's input actions, to ask about this frame; see [`SystemContext.Input`](abyss.core.systemcontext.md#input).

**Parameters**

- `player`: Which player, from zero.

### Events\<T\>

```csharp
public IReadOnlyList<Fired<T>> Events<T>() where T : unmanaged
```

The events of type `T` clips fired on the last frame, in order, each its struct as the clip's timeline set it ([`World.FiredEvents`](abyss.core.world.md#firedeventst)); read once a frame, so safe in parallel.

**Type parameters**

- `T`: The event's struct, marked [`AnimationEventAttribute`](abyss.core.animationeventattribute.md).

### TryRead\<T\>

```csharp
public bool TryRead<T>(ulong entity, out T value) where T : unmanaged
```

Another entity's component `T`, read at once: `false` where the entity is gone or carries none ([`World.TryRead`](abyss.core.world.md#tryreadt)). Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel).

**Type parameters**

- `T`

**Parameters**

- `entity`
- `value`

```csharp
if (context.TryRead(turret.Target.Entity, out GlobalTransform target)) { ... }
```

### Write\<T\>

```csharp
public bool Write<T>(ulong entity, in T value) where T : unmanaged
```

Writes another entity's component `T` at once, which later systems see as changed: `false` where the entity is gone or carries none ([`World.Write`](abyss.core.world.md#writet)). Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel).

**Type parameters**

- `T`

**Parameters**

- `entity`
- `value`

### Text

```csharp
public SharedText Text(string? text)
```

A text holding `text`, for a [`SharedText`](abyss.core.sharedtext.md) field: `label.Caption = context.Text($"Score {score}")` ([`World.Text`](abyss.core.world.md#text)). Safe in parallel, under the text store's lock; not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel).

**Parameters**

- `text`

### Text

```csharp
public SharedText Text(ref SharedTextHandler text)
```

A text an interpolated string writes, `context.Text($"Score {score}")`, with no string made, nor anything else ([`World.Text`](abyss.core.world.md#text-1)); refused where [`SystemContext.Text`](abyss.core.systemcontext.md#text) is.

**Parameters**

- `text`

### Text

```csharp
public SharedText Text(scoped ReadOnlySpan<char> text)
```

A text holding `text`, from a buffer of the caller's ([`Text`](abyss.core.world.md#text-2)); refused where [`SystemContext.Text`](abyss.core.systemcontext.md#text) is.

**Parameters**

- `text`

### TextOf

```csharp
public string TextOf(SharedText text)
```

The string a text holds; see [`World.TextOf`](abyss.core.world.md#textof), and [`SystemContext.Text`](abyss.core.systemcontext.md#text) for where it is refused.

**Parameters**

- `text`

### Resource\<T\>

```csharp
public Res<T> Resource<T>(int index) where T : unmanaged
```

Read-only access to a declared resource, by the index it was declared at; fetched once for the run, so free here.

**Type parameters**

- `T`

**Parameters**

- `index`

### ResourceMut\<T\>

```csharp
public ResMut<T> ResourceMut<T>(int index) where T : unmanaged
```

Read/write access to a declared resource, by declaration index.

**Type parameters**

- `T`

**Parameters**

- `index`

Not inside [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel), where slices would write it at once.

### ForEachChunkParallel

```csharp
public void ForEachChunkParallel(ParallelChunkBody body, int minimumSlice = 1024)
```

Runs `body` over this system's chunks a slice at a time, across the machine's cores, and returns when every one has run: for a loop over many entities that each stand alone.

**Parameters**

- `body`: What runs for each slice. A `static` lambda, so nothing is allocated for it.
- `minimumSlice`: The fewest rows a slice is given: more for a loop whose rows cost little.

**Exceptions**

- `InvalidOperationException`: Called inside another [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel).

```csharp
schedule.Add("Wobble", [transform.Write(), wobble.Write()], static context =>
    context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
    {
        Span<Transform> transforms = chunk.GetSpan<Transform>(0);
        Span<Wobble> wobbles = chunk.GetSpan<Wobble>(1);
        for (int i = 0; i < transforms.Length; i++)
        {
            ref Wobble bob = ref wobbles[i];
            bob.Phase += bob.Speed * slice.DeltaTime;
            transforms[i].TranslationY = bob.Height * MathF.Sin(bob.Phase);
        }
    }));
```

A slice is part of one chunk, its spans starting at its first row. It has its chunk, [`SystemContext.DeltaTime`](abyss.core.systemcontext.md#deltatime), [`SystemContext.Frame`](abyss.core.systemcontext.md#frame), [`SystemContext.Resource`](abyss.core.systemcontext.md#resourcet) and [`SystemContext.Selection`](abyss.core.systemcontext.md#selection); anything that changes the world or belongs to the whole system is refused ([`SystemContext.Commands`](abyss.core.systemcontext.md#commands), [`SystemContext.Gizmos`](abyss.core.systemcontext.md#gizmos), [`SystemContext.ResourceMut`](abyss.core.systemcontext.md#resourcemutt), [`SystemContext.Assets`](abyss.core.systemcontext.md#assets), [`SystemContext.Scenes`](abyss.core.systemcontext.md#scenes), [`SystemContext.Services`](abyss.core.systemcontext.md#services), [`SystemContext.Events`](abyss.core.systemcontext.md#eventst), [`SystemContext.Input`](abyss.core.systemcontext.md#input), any world call), even with a single slice, so a small test catches what a large game would. The result equals a single thread's as long as each slice writes only its own rows; a slice that throws skips the slices not yet started and is rethrown here. It stops allocating after a frame or two.
