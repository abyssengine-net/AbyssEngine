# GameCode

Class in `Abyss.Core`, from `Abyss.Core`.

Game code that runs between frames on the engine thread (a flow, a plugin's start hook), and what it can await there: the next frame, seconds of game time, a load.

```csharp
public abstract class GameCode
```

## Remarks

Whatever it awaits, it resumes on the engine thread between frames, where it has the world to itself: after `await http.GetStringAsync(url)` it may spawn, load and write as freely as before. The request itself runs wherever .NET runs it; only the continuation comes back, once a frame, before the systems run.

It stops with the game: [`GameCode.Stopping`](abyss.core.gamecode.md#stopping) is canceled when the game stops (Stop in the editor, quitting, a script rebuild), and pending awaits never resume, so no line after an `await` runs against a world that has moved on. Pass the token to whatever accepts one, such as `HttpClient`, so the wait ends too.

## Properties

### World

```csharp
public World World { get; }
```

The world, the code's own between frames.

### Stopping

```csharp
public CancellationToken Stopping { get; }
```

Canceled when the game stops: Stop in the editor, quitting, or the game's scripts built again.

### Assets

```csharp
public AssetAccess Assets { get; }
```

The world's assets, as a system reaches them: loaded by address or by path.

### Scenes

```csharp
public SceneAccess Scenes { get; }
```

The world's scenes, as a system reaches them: loaded by address or by path.

### Packs

```csharp
public PackAccess Packs { get; }
```

The world's packs: one mounted over the others, and taken away again.

## Methods

### NextFrame

```csharp
public Task NextFrame()
```

Waits for the next frame of the game's: comes back once, before its systems run.

### Seconds

```csharp
public Task Seconds(float seconds)
```

Waits for `seconds` of the game's time, which does not pass while it is paused.

**Parameters**

- `seconds`

### Until

```csharp
public Task Until(Func<bool> done)
```

Waits until `done` says so, asking it once a frame.

**Parameters**

- `done`

### Loaded

```csharp
public Task<AssetState> Loaded(PrefabId prefab)
```

Waits for a prefab's load to end, and says how: [`AssetState.Loaded`](abyss.core.assetstate.md) or [`AssetState.Failed`](abyss.core.assetstate.md).

**Parameters**

- `prefab`

### Loaded

```csharp
public Task<AssetState> Loaded(MeshId mesh)
```

Waits for a mesh's load to end, and says how.

**Parameters**

- `mesh`

### Loaded

```csharp
public Task<AssetState> Loaded(MaterialId material)
```

Waits for a material's load to end, and says how.

**Parameters**

- `material`

### Loaded

```csharp
public Task<AssetState> Loaded(ImageId image)
```

Waits for an image's load to end, and says how.

**Parameters**

- `image`

### Loaded

```csharp
public Task<AssetState> Loaded(AudioClipId clip)
```

Waits for a sound clip's load to end, and says how.

**Parameters**

- `clip`

### Loaded

```csharp
public Task<SceneState> Loaded(SceneId scene)
```

Waits for a scene's load to end, and says how: [`SceneState.Active`](abyss.core.scenestate.md), [`SceneState.Ready`](abyss.core.scenestate.md) for one held, or [`SceneState.None`](abyss.core.scenestate.md) for one that failed.

**Parameters**

- `scene`

### Unloaded

```csharp
public Task Unloaded(SceneId scene)
```

Waits for a scene to be gone, unloaded or never loaded.

**Parameters**

- `scene`

### AnimationEvent\<T\>

```csharp
public Task<Fired<T>> AnimationEvent<T>(ulong animator) where T : unmanaged
```

The next event of type `T` a clip fires on `animator`: awaited, it is the event, its struct as the clip's timeline set it.

**Type parameters**

- `T`: The event's struct, marked [`AnimationEventAttribute`](abyss.core.animationeventattribute.md).

**Parameters**

- `animator`: The animator: a model's instance's root.

### Play

```csharp
public Task<bool> Play(ulong animator, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
```

Plays a clip on an animator, as [`World.Play`](abyss.core.world.md#play) does, and waits for it to end: true once it has played to its end, false once it was stopped, replaced, or refused for one of a higher priority playing on its layer - `if (await Play(fox, attack, layer: "Upper", priority: 5))`. One that loops ends only as it is stopped or replaced.

**Parameters**

- `animator`: The animator.
- `clip`: The clip.
- `fade`: How long it takes to come in, in seconds; zero or more.
- `loop`: Whether it loops; null for as the clip says.
- `layer`: The controller's layer it plays on, by its name; null for the first.
- `priority`: How much it matters: one playing on its layer is replaced only by one as high or higher.

**Exceptions**

- `AbyssException`: The animator is not there, the clip id names none, or the fade is no time.

### Ended

```csharp
public Task<bool> Ended(AnimationAction action)
```

Waits for an action to end: true once it has played to its end, false once it was stopped, replaced or refused, or its animator is gone.

**Parameters**

- `action`: The action, as [`World.Play`](abyss.core.world.md#play) gave it.

### Rebind

```csharp
public Task<RebindResult?> Rebind(PlayerInput input, ActionName action, int binding = 0, string? part = null, RebindOptions? options = null)
```

Listens for what the player presses next and binds the `binding`th binding of `action` to it, as [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind) does; null where it was canceled, by Escape or Start unless `options` say otherwise - `RebindResult? done = await flow.Rebind(input, Actions.Player.Jump);`.

**Parameters**

- `input`
- `action`
- `binding`
- `part`
- `options`

**Exceptions**

- `ArgumentException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).
- `ArgumentOutOfRangeException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).

Heard is what goes down after it begins - not the click that began it - on the device the binding reads now, and what fits it: a key or button for a button or a composite's part, a stick for a vector. Anything else is passed over, and it listens on. There is one ear: the editor's Input page listening as well hears the same.

### Prepare

```csharp
public Task Prepare(IEnumerable<(MeshId Mesh, MaterialId Material)>? draws = null, IEnumerable<PrefabId>? prefabs = null, IEnumerable<ulong>? instances = null)
```

Draws once, unseen, what the game will draw (each mesh with its material, an instance of each prefab, each instance the game set up, their particles emitting) and waits until the GPU has compiled what they need: what a game does while loading, so nothing it draws later stalls a frame the first time it is seen. Each is loaded first; one that fails to load is skipped.

**Parameters**

- `draws`: Each mesh, with the material it will be drawn with.
- `prefabs`: Each prefab that will be instanced.
- `instances`: The top of each instance the game made and set up as it will be drawn (for example, an emitter given a material); owned by the engine from then on, and despawned when done.

On Windows, Linux and Android the engine compiles off the frame, and new things show a frame or two late. On macOS and in a browser it compiles on the frame, which waits: tens of milliseconds per pipeline, and seconds in a browser for Bevy's lit surface. A browser caches what it compiled, so this mostly helps a new player's first visit.

A pipeline depends on how the camera draws, fog included, so prepare once the cameras are set up as the game will use them, or what is prepared is compiled for another camera.
