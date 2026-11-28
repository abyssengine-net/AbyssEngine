# SceneLoader

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Loads scenes into a world and unloads them while a game plays, a slice at a time, so that no frame pays for a whole scene.

```csharp
public sealed class SceneLoader
```

## Remarks

**Three phases.** The file (text, or a built game's [`SceneImage`](abyss.core.scenes.sceneimage.md)) is read and parsed on the thread pool. The scene is built in slices, as many pieces a frame as fit [`SceneLoader.Budget`](abyss.core.scenes.sceneloader.md#budget), into a loading scene nothing of which is seen ([`World.SetSceneLoading`](abyss.core.world.md#setsceneloading)). Then it is shown all at once, or held [`SceneState.Ready`](abyss.core.scenestate.md) until [`SceneLoader.Activate`](abyss.core.scenes.sceneloader.md#activate), or shown a few entities a frame ([`ScenePace.Gradual`](abyss.core.scenepace.md)). An unload hides the scene at once and despawns it in slices, children first; a gradual one only despawns.

**Asked from anywhere, done in one place.** [`SceneLoader.Load`](abyss.core.scenes.sceneloader.md#load), [`SceneLoader.Unload`](abyss.core.scenes.sceneloader.md#unload) and [`SceneLoader.Activate`](abyss.core.scenes.sceneloader.md#activate) may be called from systems running in parallel, as [`SystemContext.Scenes`](abyss.core.systemcontext.md#scenes) does: each is queued and the scene's id handed back at once. [`SceneLoader.Step`](abyss.core.scenes.sceneloader.md#step) does the work once a frame, between frames, on the thread that runs them.

**A path is under the world's assets** ([`World.AssetRoot`](abyss.core.world.md#assetroot)): `scenes/level.scene`, looked for first in a pack mounted on the world ([`World.MountPack`](abyss.core.world.md#mountpack)). A failure (no file, one this build cannot read) is logged under `scene` and the scene is gone; what a file could not say exactly is a warning when it is shown.

## Properties

### Budget

```csharp
public TimeSpan Budget { get; set; }
```

How long each frame's step may build and despawn for: four milliseconds unless the game says otherwise, a quarter of a frame at 60 FPS.

Checked after each piece, so a step does at least one and overruns by one piece at most. Zero builds one piece a frame.

### Database

```csharp
public AssetDatabase Database { get; set; }
```

What every file under the assets is called, so a scene finds a file that moved; empty to follow paths alone.

### Prefabs

```csharp
public IPrefabSource Prefabs { get; set; }
```

Where the prefabs a scene instances are read from.

### Cache

```csharp
public string Cache { get; set; }
```

Where the imports of the project's models are, which a game's code reads a model's prefab from ([`World.LoadPrefab`](abyss.core.world.md#loadprefab)), its whole path; empty for the cache beside the assets, [`ModelImporter.CacheFolder`](abyss.core.modelimporter.md#cachefolder), where the editor keeps it.

### LetsGo

```csharp
public bool LetsGo { get; set; }
```

Whether a load lets go of what it loaded (meshes, materials, images) once its entities hold it, so it goes when the scene is unloaded. A game's do; the editor keeps what it loaded, which an undo may name again, and lets go of what a game played loaded when it stops.

### IsBusy

```csharp
public bool IsBusy { get; }
```

Whether anything is being loaded or unloaded, or is held ready.

## Methods

### Load

```csharp
public SceneId Load(string path, SceneMode mode = Single, bool hold = false, ScenePace pace = AtOnce)
```

Starts loading a scene, and says which it is: at once, before any of it is read.

**Parameters**

- `path`: The scene's file, under the world's assets: `scenes/level.scene`.
- `mode`: [`SceneMode.Single`](abyss.core.scenemode.md) to unload every other scene when this one is shown; [`SceneMode.Additive`](abyss.core.scenemode.md) to keep them.
- `hold`: Whether to hold it once it is built, [`SceneState.Ready`](abyss.core.scenestate.md), until [`SceneLoader.Activate`](abyss.core.scenes.sceneloader.md#activate): for a game that shows a loading screen until the player presses on.
- `pace`: Whether it is shown all at once, the default, or over several frames, a few entities at a time, for a scene big enough that all at once would be felt; see [`ScenePace`](abyss.core.scenepace.md). A single one unloads the others at the same pace.

**Returns** The scene, which [`SceneLoader.StateOf`](abyss.core.scenes.sceneloader.md#stateof) and [`SceneLoader.ProgressOf`](abyss.core.scenes.sceneloader.md#progressof) follow.

### Load

```csharp
public SceneId Load(SceneAddress scene, SceneMode mode = Single, bool hold = false, ScenePace pace = AtOnce)
```

Starts loading a scene by its key - `Addresses.Scenes.Level` - found by its identity wherever it is, then by its address; see [`SceneLoader.Load`](abyss.core.scenes.sceneloader.md#load).

**Parameters**

- `scene`: The key the build wrote for an addressable scene.
- `mode`: Whether the other scenes go once it is shown, or stay.
- `hold`: Whether to hold it, built, until [`SceneLoader.Activate`](abyss.core.scenes.sceneloader.md#activate).
- `pace`: Whether it is shown all at once, or over several frames, a few entities at a time.

### Load

```csharp
public SceneId Load(SceneRef scene, SceneMode mode = Single, bool hold = false, ScenePace pace = AtOnce)
```

Starts loading the scene a component names, found by its identity wherever it is; see [`SceneLoader.Load`](abyss.core.scenes.sceneloader.md#load).

**Parameters**

- `scene`: What the component holds: a scene's identity.
- `mode`: Whether the other scenes go once it is shown, or stay.
- `hold`: Whether to hold it, built, until [`SceneLoader.Activate`](abyss.core.scenes.sceneloader.md#activate).
- `pace`: Whether it is shown all at once, or over several frames, a few entities at a time.

**Exceptions**

- `ArgumentException`: It names no scene.

### Activate

```csharp
public void Activate(SceneId scene)
```

Lets a scene held ready be shown, at the next step; one not held is shown when it is built anyway.

**Parameters**

- `scene`

### Unload

```csharp
public void Unload(SceneId scene, ScenePace pace = AtOnce)
```

Starts unloading a scene: at the next step everything in it is hidden at once, and then despawned a slice at a time, everything under an entity before it, the scene last. A scene still loading stops loading.

**Parameters**

- `scene`: The scene to unload.
- `pace`: [`ScenePace.Gradual`](abyss.core.scenepace.md) to hide nothing and only despawn it, within the budget, so that no frame pays even for hiding it; what is not despawned yet is still seen. A scene asked to go twice goes at the pace it was first asked to.

### StateOf

```csharp
public SceneState StateOf(SceneId scene)
```

Where a scene is: loading, held ready, shown, unloading - or none, for one gone or never there.

**Parameters**

- `scene`

A scene made some other way - opened in the editor, applied with [`SceneFile`](abyss.core.scenes.scenefile.md) - is [`SceneState.Active`](abyss.core.scenestate.md) from the first step after it is made.

### ProgressOf

```csharp
public float ProgressOf(SceneId scene)
```

How far a scene's load has got, from nothing to all of it: one for a scene shown or held ready.

**Parameters**

- `scene`

A scene shown gradually counts the pieces it is shown in among its pieces, so it is all of it once all of it is shown, and a little short of that while it is held ready.

### Step

```csharp
public void Step()
```

Does this frame's loading and unloading, within [`SceneLoader.Budget`](abyss.core.scenes.sceneloader.md#budget): on the thread that runs the frame, between the frames systems run in, once a frame.

### Forget

```csharp
public void Forget()
```

Drops every load and unload, as they are: what Stop does, before it puts the world back as it was when Play was pressed - which takes away whatever they had made.

## Constants

### LogSource

```csharp
public const string LogSource = "scene"
```

What a load's news is written to the log as.
