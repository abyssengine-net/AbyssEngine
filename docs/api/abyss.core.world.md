# World

Class in `Abyss.Core`, from `Abyss.Core`.

A Bevy ECS world that C\# gameplay code operates on directly.

```csharp
public sealed class World : IDisposable
```

## Remarks

Component data lives in Bevy's native memory and is never copied: a query resolves to [`Chunk`](abyss.core.chunk.md)s whose columns are `Span{T}`s over the real storage. Not thread-safe: use a world from one thread at a time.

## Properties

### AddOns

```csharp
public AddOnList AddOns { get; }
```

The add-ons the game's main pack lists - the first pack mounted - which its build made apart, for it to attach once it has them; the project's, while the editor plays the game ([`World.SimulateAddOns`](abyss.core.world.md#simulateaddons)); none for a game playing from its folders otherwise.

### Application

```csharp
public GameApplication Application { get; }
```

The game as an application: its name and version, whether it is in the editor, and Quit; see [`GameApplication`](abyss.core.gameapplication.md).

### Audio

```csharp
public WorldAudio Audio { get; }
```

Sound, as a game plays it from its code; see [`WorldAudio`](abyss.core.worldaudio.md).

### BakersVersion

```csharp
public int BakersVersion { get; }
```

A number that changes as bakers are registered and let go of, for the editor to see they have.

### BakesWantedCount

```csharp
public int BakesWantedCount { get; }
```

How many models plugins have asked to be baked since the world was made; see [`World.BakesWanted`](abyss.core.world.md#bakeswanted).

### Cameras

```csharp
public WorldCameras Cameras { get; }
```

Cameras, as a game shakes them, turns their shots and points them at render textures; see [`WorldCameras`](abyss.core.worldcameras.md).

### Colliders

```csharp
public WorldColliders Colliders { get; }
```

The physics packages' colliders, as particles and cameras cast against them; see [`WorldColliders`](abyss.core.worldcolliders.md).

### DataAssetsVersion

```csharp
public int DataAssetsVersion { get; private set; }
```

A number that changes whenever a kind of data asset is registered or let go of, for an editor to see the list has.

### Display

```csharp
public GameDisplay Display { get; }
```

How the game is shown as it plays, and how many frames a second it draws; see [`GameDisplay`](abyss.core.gamedisplay.md).

### EditableInScene

```csharp
public IReadOnlyList<SceneEditable> EditableInScene { get; }
```

Every component the editor can edit in its Scene view, and what its button reads: each a plugin said, a Line's points ([`World.LinePoints`](abyss.core.world.md#linepoints)) and a Spline's knots ([`World.SplineKnots`](abyss.core.world.md#splineknots)). Engine thread.

### MenuItems

```csharp
public IReadOnlyList<EditorMenuItem> MenuItems { get; }
```

The items plugins put in the editor's menus, in the order they were put there.

### MenuItemsVersion

```csharp
public int MenuItemsVersion { get; private set; }
```

Moves on whenever an item is put in or taken out: what the editor reads them again at.

### EditorWindows

```csharp
public IReadOnlyList<EditorWindowItem> EditorWindows { get; }
```

The windows plugins gave the editor, in the order they were given.

### EditorWindowsVersion

```csharp
public int EditorWindowsVersion { get; private set; }
```

Moves on whenever a window is given or taken away: what the editor reads them again at.

### ImportersVersion

```csharp
public int ImportersVersion { get; }
```

A number that changes as importers are registered and let go of, for the editor to see they have.

### Services

```csharp
public Services Services { get; }
```

The objects a game keeps that are no data of the ECS's - a web client, a save system - found by their type. See [`Services`](abyss.core.services.md).

### Selection

```csharp
public EditorSelection Selection { get; }
```

What the editor has picked, for the game's C\# systems to read as [`SystemContext.Selection`](abyss.core.systemcontext.md#selection): what [`Select`](abyss.core.world.md#select) last said, and nothing in a game on its own.

### Time

```csharp
public GameTime Time { get; }
```

The game's clock: this frame's share of the game's time, the time since it started, its fixed step and how fast it runs. See [`GameTime`](abyss.core.gametime.md).

### Ui

```csharp
public GameUi Ui { get; }
```

The game's interface as it plays: the documents its UI Documents show; see [`GameUi`](abyss.core.gameui.md).

### GameViewOverlays

```csharp
public IReadOnlyList<GameViewOverlayItem> GameViewOverlays { get; }
```

The drawings plugins gave the Game view, in the order they were given, which is the order they are drawn in.

### Layers

```csharp
public LayerSettings Layers { get; }
```

The project's layers by name, as the game or the editor last told them ([`World.UseLayers`](abyss.core.world.md#uselayers)).

### Lights2D

```csharp
public WorldLights2D Lights2D { get; }
```

2D lights, as a game asks them how lit a point is; see [`WorldLights2D`](abyss.core.worldlights2d.md).

### Lines

```csharp
public WorldLines Lines { get; }
```

Lines, as a game drives them from its code; see [`WorldLines`](abyss.core.worldlines.md).

### Localization

```csharp
public Localization Localization { get; }
```

The game's languages and strings, and the language the player uses; see [`Localization`](abyss.core.localization.md).

### Network

```csharp
public GameNetwork Network { get; }
```

The game's network: hosting, serving, joining, and the messages between a server and its players; see [`GameNetwork`](abyss.core.gamenetwork.md).

### PackageFolders

```csharp
public IReadOnlyDictionary<string, string> PackageFolders { get; }
```

Each package put in, by id, and its folder, whole.

### Packs

```csharp
public IReadOnlyList<Pack> Packs { get; }
```

The packs mounted on this world, the first mounted first, each opened again for reading from any thread: what a scene is read from off the frame.

### Particles

```csharp
public WorldParticles Particles { get; }
```

Particles, as a game plays them from its code; see [`WorldParticles`](abyss.core.worldparticles.md).

### GameMode

```csharp
public GameMode GameMode { get; set; }
```

Which of the game's own systems - its Rust plugins' - run on this world's frames.

**Exceptions**

- `ArgumentOutOfRangeException`: Set to a value that is not one of the modes.

[`GameMode.Playing`](abyss.core.gamemode.md) in a new world, so a game plays from its first frame. Setting it takes effect from the next of the game's schedules to run, which may be later in the same frame: set from inside the frame loop, the game's `Update` and what follows it run in that frame. Bevy's clock, which the game's Rust systems read, is held while it says [`GameMode.Paused`](abyss.core.gamemode.md), so the game's time does not move while it is paused.

### InputActions

```csharp
public InputActions InputActions { get; }
```

The input actions in use: what [`World.UseInputActions`](abyss.core.world.md#useinputactions) was last given, or [`InputActions.Default`](abyss.core.inputactions.md#default) from when the world was made.

A copy of what the world was given: changing it changes nothing until it is given again.

### Input

```csharp
public PlayerInput Input { get; }
```

Player zero's input actions, to ask about each frame; see [`PlayerInput`](abyss.core.playerinput.md).

### Cursor

```csharp
public GameCursor Cursor { get; }
```

The cursor as the game asks for it: held for a camera turned by the mouse, and hidden. A game on its own has it on its window; the editor holds it in the Game panel while the panel has focus, and Escape lets it go there until a click into the panel takes it again.

### HeardInput

```csharp
public HeardInput? HeardInput { get; }
```

What has been heard since [`World.ListenForInput`](abyss.core.world.md#listenforinput) began, or null for nothing yet.

### Preferences

```csharp
public Preferences Preferences { get; }
```

The player's own data: typed settings and files, in a folder of theirs; see [`Preferences`](abyss.core.preferences.md).

### SettingsProblemsVersion

```csharp
public int SettingsProblemsVersion { get; private set; }
```

A number that changes whenever [`World.CheckSettings`](abyss.core.world.md#checksettings) finds other problems than before, for an editor to see.

### SettingsVersion

```csharp
public int SettingsVersion { get; private set; }
```

A number that changes whenever settings are registered or let go of, for an editor to see the list has.

### Missing

```csharp
public IReadOnlyList<(string Name, ComponentId Id)> Missing { get; }
```

Every component kept that no code declares any more, by name, in the order they went missing.

### Splines

```csharp
public WorldSplines Splines { get; }
```

Splines, as a game reads them along and sets their knots from its code; see [`WorldSplines`](abyss.core.worldsplines.md).

### Terrains

```csharp
public WorldTerrains Terrains { get; }
```

Terrains, as a game reads their ground from its code; see [`WorldTerrains`](abyss.core.worldterrains.md).

### Tilemaps

```csharp
public WorldTilemaps Tilemaps { get; }
```

Tilemaps, as a game drives them from its code; see [`WorldTilemaps`](abyss.core.worldtilemaps.md).

### Trails

```csharp
public WorldTrails Trails { get; }
```

Trails, as a game drives them from its code; see [`WorldTrails`](abyss.core.worldtrails.md).

### VideoPreviews

```csharp
public WorldVideoPreviews VideoPreviews { get; }
```

The editor's own videos: see [`WorldVideoPreviews`](abyss.core.worldvideopreviews.md).

### Videos

```csharp
public WorldVideos Videos { get; }
```

The world's Video Players, from code: see [`WorldVideos`](abyss.core.worldvideos.md).

### SceneLoader

```csharp
public SceneLoader SceneLoader { get; }
```

Loads and unloads this world's scenes a slice at a time; a system reaches it through [`SystemContext.Scenes`](abyss.core.systemcontext.md#scenes), and whatever runs the frames steps it once a frame.

### AssetRoot

```csharp
public string? AssetRoot { get; private init; }
```

The folder the world's assets are read from, as [`AssetSetup`](abyss.core.assetsetup.md) named it, which a scene's path is under (`scenes/level.scene`); null for a world made without assets.

### Version

```csharp
public ulong Version { get; }
```

The world's structural version, cached on this side so a chunk's staleness check is a field comparison, not a call. A spawn or despawn may move Bevy's tables and so invalidates chunks; refreshed after every mutating call here, and by [`World.RefreshVersion`](abyss.core.world.md#refreshversion) after any other.

### EntityCount

```csharp
public int EntityCount { get; }
```

Number of live entities. Diagnostic only: this walks entity metadata.

### AnimationEvents

```csharp
public IReadOnlyCollection<string> AnimationEvents { get; }
```

The animation events registered with this world, by the names clips' events name them by.

### AnimationEventsVersion

```csharp
public int AnimationEventsVersion { get; private set; }
```

A number that changes whenever an animation event is registered, for an editor to see the list has.

### ComponentsVersion

```csharp
public int ComponentsVersion { get; private set; }
```

A number that changes whenever a component is registered with a field table, for an editor to see what curves can name has.

### BorrowChecking

```csharp
public bool BorrowChecking { get; set; }
```

Whether development-time borrow checking is active; off by default. When on, resolving a query borrows the components its terms name, and a resolve aliasing an outstanding borrow fails: two queries writing one column at once. Costs a counter per component per resolve: for development builds.

### SystemCount

```csharp
public int SystemCount { get; }
```

Number of systems registered with this world.

### LoopEnded

```csharp
public bool LoopEnded { get; private set; }
```

Whether [`RunFrameLoop`](abyss.core.world.md#runframeloop) ran and ended, taking the world with it: every call on it fails with `AbyssStatus.AppExited` from then on, so what is let go of afterwards - a game stopped as the editor closes - asks nothing of it.

### LoopOnPage

```csharp
public bool LoopOnPage { get; private set; }
```

Whether [`RunFrameLoop`](abyss.core.world.md#runframeloop) started the loop on a page's frames, in a browser, and returned as it did: the world is the page's from then on, run for as long as the page is open, and [`World.Dispose`](abyss.core.world.md#dispose) lets it be.

## Methods

### SimulateAddOns

```csharp
public void SimulateAddOns(AddOnList? list, bool attached, long bytesPerSecond)
```

Plays the game with the project's add-ons, as the editor's Play does: `list` is the project's add-on groups, each with its files' catalog, every one attached, as the Game panel's Add-ons at Attached has them, or none, as a new player has them at To Download, so a load of what only one holds finds nothing and says which add-on. A download takes as long as the add-on's size at `bytesPerSecond` - at once for 0 - and attaches it from the project. Null stops, the game's folders read as they are.

**Parameters**

- `list`
- `attached`
- `bytesPerSecond`

### IsAttached

```csharp
public bool IsAttached(AddOn addOn)
```

Whether a build of an add-on is attached: a pack mounted whose stamp says it is the game's, of the add-on's group; as the editor plays the game, one of the project's attached.

**Parameters**

- `addOn`

### WhyNotAttached

```csharp
public string? WhyNotAttached(string path)
```

Why the pack at `path` is not one the game attaches, or null where it is: a pack another game's build made, or one no build stamped, where the game's own are stamped.

**Parameters**

- `path`

**Exceptions**

- `AbyssException`: It is not a pack this build reads.

### Unattached

```csharp
public AddOn? Unattached(AssetGuid id, string address)
```

The add-on listed as holding an asset - by its identity, else its address - that is not attached; null for none.

**Parameters**

- `id`
- `address`

### FillAddedInEditor

```csharp
public void FillAddedInEditor(ulong entity, ComponentId component)
```

Fills `component`, just put on `entity` by the editor, as the plugins asked ([`Schedule.WhenAddedInEditor`](abyss.core.schedule.md#whenaddedineditort)): what the editor calls as it adds one, and nothing else. Engine thread.

**Parameters**

- `entity`
- `component`

### FollowSpriteResize

```csharp
public void FollowSpriteResize(ulong entity, Vector2 from, Vector2 to)
```

Changes what is on `entity` as the plugins asked ([`Schedule.WhenSpriteResizedInEditor`](abyss.core.schedule.md#whenspriteresizedineditort)), its sprite just resized by the editor from `from` to `to`: what the editor calls as it resizes one, and nothing else. Nothing where the size did not change. Engine thread.

**Parameters**

- `entity`
- `from`
- `to`

### Addressed

```csharp
public string? Addressed(string address)
```

The file an address names: in the packs mounted, the last mounted first, and then in the project's folders; null for an address nothing has.

**Parameters**

- `address`: The address, matched exactly.

An address is a file's while it is ticked Addressable in the editor - its path, unless it was given another - and a built game's pack keeps it in its [`AssetCatalog`](abyss.core.assetcatalog.md). Where two files have one address, the first by path.

### Labeled

```csharp
public IReadOnlyList<string> Labeled(string label)
```

The addressable files with a label, by path: the packs' mounted, the last mounted first, and then the project's, each once.

**Parameters**

- `label`: The label, matched exactly.

### LoadClip

```csharp
public ClipId LoadClip(string path)
```

Starts loading a model's clip - `models/fox.gltf#Walk` - or a clip file - `sprites/coin.anim` - and returns the id it will be known by: a model's read with its skins and clips, off the frame, and a clip file at once; playable at once, moving what it plays on once it has landed. A clip file's frames are shown by the animator's own sprite; see [`AnimationClipFiles`](abyss.core.animationclipfiles.md).

**Parameters**

- `path`: The model's path under the asset root, `#`, and the clip's name.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path names no clip.

The same clip again is the same id, held once more, as a mesh's path is; each load is let go of with [`World.Release`](abyss.core.world.md#release). [`World.StateOf`](abyss.core.world.md#stateof) says whether it has landed, and failed for a model with no clip of its name - whose clips the log lists.

### LoadClip

```csharp
public ClipId LoadClip(ClipAddress clip)
```

Starts loading a clip by its key - a model's, `Addresses.Fox.Walk`, or a clip file's - found by its identity wherever it is, then by its address.

**Parameters**

- `clip`: The key the build wrote for a clip of an addressable model, or an addressable clip file.

### StateOf

```csharp
public AssetState StateOf(ClipId clip)
```

How far along a clip's load is.

**Parameters**

- `clip`

### PathOf

```csharp
public string PathOf(ClipId clip)
```

What a clip was loaded by: its model's path, `#`, and its name.

**Parameters**

- `clip`

**Exceptions**

- `AbyssException`: The world never gave out that id, or it has gone.

### Release

```csharp
public void Release(ClipId clip)
```

Lets go of one load of a clip; what plays it plays it on, and it goes once nothing does.

**Parameters**

- `clip`

### Play

```csharp
public AnimationAction Play(ulong entity, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
```

Plays a clip on an animator: faded in from what it was playing over `fade` seconds, or cut to at once for zero; looping or once as `loop` says, or as the clip's Loop setting says for null. Returns the action, which reports its progress.

**Parameters**

- `entity`: The animator: an entity with an `Animator`, such as a model instance's root.
- `clip`: The clip.
- `fade`: The fade-in time in seconds; zero or more.
- `loop`: Whether it loops; null for the clip's setting.
- `layer`: The controller layer it plays on, by name; null for the first.
- `priority`: Its priority: a clip playing on its layer is replaced only by one of equal or higher priority.

**Exceptions**

- `AbyssException`: The entity is gone, the clip id names nothing, or the fade is invalid.

Playing what is already playing continues it, so a system may request its clip every frame; a clip that played once and finished starts again. An entity without an animator yet (an instance not built) plays it once it has one.

Under a controller it overrides the list of the layer `layer` names (the first for null) until it finishes or is stopped. A layer plays one action at a time: a new one replaces it unless the current one has a higher `priority`, in which case the new one is refused, so a flinch interrupts an attack only when it should. On an additive layer the clip's motion relative to its first frame is added. An unknown layer means the first, logged once. Without a controller, layer and priority are ignored.

Do not call it from a system, whose frame may be running; use [`CommandBuffer.Play`](abyss.core.commandbuffer.md#play) there.

### StateOf

```csharp
public ActionState StateOf(AnimationAction action)
```

How an action played on an animator is getting on, or how it ended.

**Parameters**

- `action`: The action, as [`World.Play`](abyss.core.world.md#play) gave it.

**Exceptions**

- `AbyssException`: Its animator is not there.

### SetLayerWeight

```csharp
public void SetLayerWeight(ulong entity, string layer, float weight, float fade = 0)
```

Has a layer of an animator a controller runs laid over the layers under it as much as `weight`, from 0 to 1, going there from where it is over `fade` seconds: in place of its file's weight, until the game stops.

**Parameters**

- `entity`: The animator.
- `layer`: The layer, by its name.
- `weight`: How much of it is laid over: held to 0 to 1.
- `fade`: How long it takes to get there, in seconds; zero or more.

**Exceptions**

- `AbyssException`: The entity is not there, no controller runs it as the game plays, the weight is not a number or the fade is no time.

Asked before the controller is read, it is set once it is. The first layer, which every other is laid over, is not weighed. Not from a system: there, [`CommandBuffer.SetLayerWeight`](abyss.core.commandbuffer.md#setlayerweight).

### Pose

```csharp
public void Pose(ulong entity, ClipId clip, float time)
```

Holds an animator `time` seconds into a clip, paused there, as an editor's playhead shows it: played looping, and held. Asked again with another time, it moves there; with another clip, that one is cut to, and nothing else is drawn with it.

**Parameters**

- `entity`: The animator.
- `clip`: The clip.
- `time`: How far into it, in seconds; zero or more.

**Exceptions**

- `AbyssException`: The entity is not there, the clip id names none, or the time is none.

A clip new to the animator is drawn a frame later, once Bevy has taken in the graph it was added to. An entity with no animator yet plays it once it has one, and is held at the next asking.

### CurveValue

```csharp
public (float Value, LengthUnit Unit)? CurveValue(ulong entity, string field)
```

What a curve writing `field` - `BackgroundColor.a`, `Node.width` - would start from on `entity`, as it is shown: the copy a UI document's canvas draws for an element of the draft among it, as its sheets style it. A color's part in sRGB, an angle in degrees, a length in its own unit, one the layout works out as wide or tall as it was laid out, in pixels. Null where the entity carries no such component.

**Parameters**

- `entity`
- `field`

**Exceptions**

- `AbyssException`: The field is not one a curve can write; the message says why.

### PoseUiCanvas

```csharp
public bool PoseUiCanvas(ulong entity, ClipId clip, float time)
```

Holds the copy a UI document's canvas draws for the draft's animator `entity` `time` seconds into `clip`, as the Animation window's playhead shows it: its curves written into the copy alone, never the document. Asked each frame, as the copy is made again whenever the document changes. False where the canvas draws no copy of it.

**Parameters**

- `entity`
- `clip`
- `time`

### EndUiCanvasPose

```csharp
public bool EndUiCanvasPose(ulong entity)
```

Lets go of the copy [`World.PoseUiCanvas`](abyss.core.world.md#poseuicanvas) held, what its clip wrote put back. False where the canvas draws no copy of it.

**Parameters**

- `entity`

### PoseScene

```csharp
public bool PoseScene(ulong entity, ClipId clip, float time)
```

Shows the scene's objects under the animator `entity` `time` seconds into `clip`, as the Animation window's playhead shows them: its curves' values and its turns written into what is drawn alone, from the next frame until [`World.EndScenePose`](abyss.core.world.md#endscenepose); asked again, moved there. What the editor reads and saves between frames - the Inspector, a save, an undo - is the scene as it is. Nothing is shown while the game plays. The editor's alone: a game's executable is built without it.

**Parameters**

- `entity`
- `clip`
- `time`

**Returns** Whether the clip writes anything a pose shows: a value of Bevy's or a plugin's, or a turn.

**Exceptions**

- `AbyssException`: The entity is not there, the clip is none the world has, or the time is not one.

### EndScenePose

```csharp
public void EndScenePose(ulong entity)
```

Lets go of what [`World.PoseScene`](abyss.core.world.md#posescene) showed under `entity`: drawn as it is from the next frame. Nothing where none is shown.

**Parameters**

- `entity`

### FiredClipEvents

```csharp
public IReadOnlyList<FiredClipEvent> FiredClipEvents()
```

The events clips fired on the last frame, in the order they fired: of the clips an animator plays at once, only the one drawn most fires, and a clip held by [`World.Pose`](abyss.core.world.md#pose) fires none.

### EventsOf

```csharp
public IReadOnlyList<ClipEvent> EventsOf(ClipId clip)
```

The events on a clip, in the order of their times, as its model's import settings wrote them; none until the clip has landed.

**Parameters**

- `clip`: The clip.

**Exceptions**

- `AbyssException`: The clip id names no clip.

### Stop

```csharp
public void Stop(ulong entity, string? layer = null)
```

Stops every clip an animator plays, at once, and what was played on it before it had an animator. On one a controller runs, stops only what code played over its layers' lists - over `layer`'s alone where it is named - and the lists take over again.

**Parameters**

- `entity`: The animator.
- `layer`: The controller's layer whose action is stopped, by its name; null for every layer's.

**Exceptions**

- `AbyssException`: The entity is not there.

### RootMotionOf

```csharp
public RootMotionStep RootMotionOf(ulong animator)
```

How far an animator's clips moved it on the last frame, their root motion mixed as their poses are: its travel in its own space as it stood, and its turning about its up axis. What moves the entity where its Animator's Apply Root Motion is on, and what code moves it by itself where it is off; [`RootMotionStep.None`](abyss.core.rootmotionstep.md#none) for an animator that has played no clip with root motion.

**Parameters**

- `animator`: The animator.

**Exceptions**

- `AbyssException`: The entity is not there.

### ClaimRootMotion

```csharp
public void ClaimRootMotion(ComponentId component)
```

Makes a component one that takes root motion: an animator on or under an entity carrying it, with Apply Root Motion on, does not move; what it would have moved goes to that entity, in world space, for [`World.TakeRootMotion`](abyss.core.world.md#takerootmotion). For a character controller that moves through physics, so it collides and climbs slopes. Asked again, nothing changes.

**Parameters**

- `component`: The component, as `world.Component<T>().Id` gives it.

**Exceptions**

- `AbyssException`: This world never gave out the component.

### TakeRootMotion

```csharp
public RootMotionStep TakeRootMotion(ulong entity)
```

The root motion given to an entity carrying a component that takes it since it was last taken ([`World.ClaimRootMotion`](abyss.core.world.md#claimrootmotion)): the travel in the world, and the turning about the up axis, of every animator on it or under it, added up; none left after. [`RootMotionStep.None`](abyss.core.rootmotionstep.md#none) for an entity given none.

**Parameters**

- `entity`: The entity that takes it.

**Exceptions**

- `AbyssException`: The entity is not there.

### AnimatorOf

```csharp
public AnimatorState AnimatorOf(ulong entity)
```

What an animator plays: each clip, its time and length, its weight while it fades, the one last played first.

**Parameters**

- `entity`: The animator.

**Exceptions**

- `AbyssException`: The entity is not there, or has no animator.

### ReloadAnimationClip

```csharp
public void ReloadAnimationClip(string path)
```

Reads a clip file again into the clips loaded of it, so what plays it plays it as it is now.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The path is not a clip file's, or it cannot be read; the one read before is kept.

What the editor does when a clip file is saved. One nothing has loaded is left to be read when it is.

### PackAnimationClip

```csharp
public byte[] PackAnimationClip(string path)
```

What a built game reads of a clip file: each frame's image named where it is now, and no JSON.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The path is not a clip file's, or it cannot be read.

### SetSpriteImage

```csharp
public bool SetSpriteImage(ulong entity, ImageId image, string slice)
```

Has an entity's sprite draw the slice called `slice` of `image`, an image cut into slices, giving it a `Sprite` if it carries none; false where the entity is gone.

**Parameters**

- `entity`
- `image`
- `slice`

**Exceptions**

- `AbyssException`: The image is no file's, is not cut into slices, or has no slice of that name - the message lists the ones it has - or the id names no image.

A slice is found by the name the Sprite Editor gave it, `coins_3`; the image's own settings place it, by the slice's pivot. A scene keeps the slice by its identity, as it keeps one picked in the inspector.

### SetSpriteImage

```csharp
public bool SetSpriteImage(ulong entity, SliceAddress slice)
```

Has an entity's sprite draw `slice`, a slice's key - its image loaded as [`World.LoadImage`](abyss.core.world.md#loadimage-1) loads it - giving it a `Sprite` if it carries none; false where the entity is gone.

**Parameters**

- `entity`
- `slice`

**Exceptions**

- `AbyssException`: As [`World.SetSpriteImage`](abyss.core.world.md#setspriteimage), and where the image cannot be loaded.

### PreviewSpriteFrame

```csharp
public bool PreviewSpriteFrame(ulong entity, string image, ulong? slice)
```

Has an entity's sprite drawn at another frame - the image at `image`, and its slice of identity `slice` or the whole of it - by a stand-in the engine owns, which copies the sprite's place, size and sorting and is never saved; the sprite itself is left as it is, only not drawn. What the editor previews a clip's playhead with. False where the entity is gone.

**Parameters**

- `entity`
- `image`
- `slice`

**Exceptions**

- `AbyssException`: The path is outside the asset root, or the image cannot be loaded.

### EndSpritePreview

```csharp
public bool EndSpritePreview(ulong entity)
```

Stops drawing an entity's sprite at another frame: its stand-in taken away. False where it was not.

**Parameters**

- `entity`

### FiredEvents\<T\>

```csharp
public IReadOnlyList<Fired<T>> FiredEvents<T>() where T : unmanaged
```

The events of type `T` clips fired on the last frame, in the order they fired, each its struct made of its fields: of the clips an animator plays at once, only the one drawn most fires, and a clip held by [`World.Pose`](abyss.core.world.md#pose) fires none.

**Type parameters**

- `T`: The event's struct, registered by [`RegisterAnimationEvent<T>`](abyss.core.world.md#registeranimationeventt).

Read once a frame from the engine and kept until the world's next [`World.Tick`](abyss.core.world.md#tick), so every system asking in a frame sees the same, from any thread.

### LoadImage

```csharp
public ImageId LoadImage(string path)
```

Starts loading an image from a file, relative to the asset root.

**Parameters**

- `path`: Relative to the asset root, with `/` or `\` separators.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path would escape the asset root.

Returns before the file is read: the id is usable at once, Bevy draws a fallback until the bytes arrive, and [`World.StateOf`](abyss.core.world.md#stateof-2) says how far it is. The same path gives the same id and loads once. A path leaving the asset root is refused, as a game may load a name a player typed.

### LoadImage

```csharp
public ImageId LoadImage(ImageAddress image)
```

Starts loading an image by its key - `Addresses.Icons.Coin` - found by its identity wherever it is, then by its address, and read as its file says: a sprite's pixels per unit and filtering, as a scene that names it has them.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadImage

```csharp
public ImageId LoadImage(string path, ImportSettings settings)
```

Starts loading an image, read as its own file says ([`ImportSettings`](abyss.core.importsettings.md), kept beside the file): its color rule, filtering and wrap mode, the file's facts, never a call's, as Bevy loads a path once. [`ImportSettings.NothingSaid`](abyss.core.importsettings.md#nothingsaid) loads it as [`World.LoadImage`](abyss.core.world.md#loadimage) does.

**Parameters**

- `path`: Relative to the asset root.
- `settings`: How the file says it should be read.

**Exceptions**

- `AbyssException`: Assets are not enabled, the path would escape the asset root, or a setting is one this build does not name.

### LoadMesh

```csharp
public MeshId LoadMesh(string path)
```

Starts loading a mesh from a file and returns the id that will name it.

**Parameters**

- `path`: A path under the asset root, with a sub-asset label.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path would leave the asset root.

The path names a primitive, as an entity is drawn with one: `models/pyramid.gltf#Mesh0/Primitive0`. What comes back is an ordinary mesh, as [`World.CreateMesh`](abyss.core.world.md#createmesh) makes; the file's nodes do not become entities. Returns before the mesh is read, from its model's import, never its source: one asked for before [`World.UseImportedModel`](abyss.core.world.md#useimportedmodel) waits for it. [`World.StateOf`](abyss.core.world.md#stateof-3) says how far it is.

### LoadMesh

```csharp
public MeshId LoadMesh(MeshAddress mesh)
```

Starts loading a part of a model's mesh by its key - `Addresses.Models.Door.Meshes.Frame` - its model found by its identity wherever it is, then by its address; see [`World.LoadMesh`](abyss.core.world.md#loadmesh).

**Parameters**

- `mesh`: The key the build wrote for a mesh of an addressable model.

### LoadMesh

```csharp
public MeshId LoadMesh(string path, ImportSettings settings)
```

Starts loading a mesh as [`World.LoadMesh`](abyss.core.world.md#loadmesh) does; its settings are its model import's ([`ModelImporter.Import`](abyss.core.modelimporter.md#import)), so they are only checked.

**Parameters**

- `path`: A path under the asset root, with a sub-asset label.
- `settings`: How the file says it should be read.

**Exceptions**

- `AbyssException`: Assets are not enabled, the path would leave the asset root, or a setting is one this build does not name.

### LoadMaterial

```csharp
public MaterialId LoadMaterial(string path)
```

Starts loading a material from a file, relative to the asset root.

**Parameters**

- `path`: Where the material is, relative to the asset root, with its label.

**Returns** The id the material will be known by.

The path names a material in a model, `models/pyramid.gltf#Material0`, described as its import describes it, so [`World.SpecOf`](abyss.core.world.md#specof) describes it as a created one. Returns at once: the surface is Bevy's default white until the import lands ([`World.StateOf`](abyss.core.world.md#stateof-4)), and [`World.SpecOf`](abyss.core.world.md#specof) refuses one that has not.

### LoadMaterial

```csharp
public MaterialId LoadMaterial(MaterialAddress material)
```

Starts loading a material by its key - a material file's, `Addresses.Materials.Stone`, or a model's, `Addresses.Models.Door.Materials.Wood` - found by its identity wherever it is, then by its address. A model's is what its prefab draws it as: the material file its Materials section gives it, where it gives one, which a built game's pack holds in its place.

**Parameters**

- `material`: The key the build wrote for an addressable material, or a material of an addressable model.

### LoadMaterial

```csharp
public MaterialId LoadMaterial(string path, ImportSettings settings)
```

Starts loading a material as [`World.LoadMaterial`](abyss.core.world.md#loadmaterial) does; no setting a file carries changes a material.

**Parameters**

- `path`: Where the material is, relative to the asset root, with its label.
- `settings`: How the file says it should be read.

**Returns** The id the material will be known by.

### StateOf

```csharp
public AssetState StateOf(ImageId image)
```

How far along an image's load is.

**Parameters**

- `image`

### StateOf

```csharp
public AssetState StateOf(MeshId mesh)
```

How far along a mesh's load is, or [`AssetState.NotLoaded`](abyss.core.assetstate.md) for one that was built rather than loaded.

**Parameters**

- `mesh`

### StateOf

```csharp
public AssetState StateOf(MaterialId material)
```

How far along a material's description is loading, or [`AssetState.NotLoaded`](abyss.core.assetstate.md) for one created from a [`MaterialSpec`](abyss.core.materialspec.md); the material itself exists and draws from the start.

**Parameters**

- `material`

### PathOf

```csharp
public string PathOf(ImageId image)
```

What file an image id was loaded from.

**Parameters**

- `image`

### PathOf

```csharp
public string PathOf(MeshId mesh)
```

What file a mesh was loaded from, or empty for one built from vertex data, which a scene can only name and its maker supply again.

**Parameters**

- `mesh`

### PathOf

```csharp
public string PathOf(MaterialId material)
```

What file a material was loaded from, which a scene writes it as, or empty for one created from a [`MaterialSpec`](abyss.core.materialspec.md), which a scene writes as its numbers.

**Parameters**

- `material`

### CreateMesh

```csharp
public MeshId CreateMesh(in MeshData data)
```

Creates a mesh from vertex data, crossing as spans in one call, and returns the id that names it. Checked here, where an error names the caller, not frames later inside wgpu.

**Parameters**

- `data`

**Exceptions**

- `AbyssException`: Assets are not enabled, or the vertex data cannot describe a mesh.

### UpdateMesh

```csharp
public void UpdateMesh(MeshId mesh, in MeshData data)
```

Replaces a mesh made by code with other vertex data, whole, under the same [`MeshId`](abyss.core.meshid.md): every entity drawing it draws the new data from the next frame, its bounds worked out again, and a Mesh Collider 3D of it is made again at the next physics step. Any thread. [`World.MeshRevision`](abyss.core.world.md#meshrevision) counts the replacements.

**Parameters**

- `mesh`
- `data`

**Exceptions**

- `ArgumentException`: The vertex data is not whole triples or pairs.
- `AbyssException`: The vertex data cannot describe a mesh, `mesh` names none, or it is read from a file or is one of the engine's own shapes, which only a mesh of one's own replaces.

### MeshRevision

```csharp
public uint MeshRevision(MeshId mesh)
```

How many times `mesh`'s data has been replaced ([`World.UpdateMesh`](abyss.core.world.md#updatemesh)) since it was made: 0 for one never replaced, and for an id that names no mesh. Something made of a mesh at one revision - a collider's shape - is of another mesh at the next. Any thread.

**Parameters**

- `mesh`

### CreateMaterial

```csharp
public MaterialId CreateMaterial(MaterialSpec spec)
```

Creates a material and returns the id that names it.

**Parameters**

- `spec`

Start from [`MaterialSpec.Default`](abyss.core.materialspec.md#default), not `default`: a zeroed material is black and fully transparent.

### MeshOf

```csharp
public (MeshId Mesh, MaterialId Material)? MeshOf(ulong entity)
```

What mesh and material an entity is drawn with, or `null` if it has none, or one the engine did not create, such as a plugin's, which has no id here.

**Parameters**

- `entity`

### SpecOf

```csharp
public MaterialSpec SpecOf(MaterialId material)
```

What a material was created from, as it was described: the caller's intent, kept by the engine, not whatever a system changed the material to since.

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: No material has that id.

### UpdateMaterial

```csharp
public void UpdateMaterial(MaterialId material, MaterialSpec spec)
```

Changes a material that already exists, for everything drawn with it at once, as they share it.

**Parameters**

- `material`: Which material.
- `spec`: What it should be from now on.

**Exceptions**

- `AbyssException`: No material has that id, the spec names a texture that does not exist, or its [`MaterialSpec.Transparency`](abyss.core.materialspec.md#transparency) is not a rule this build names.

The whole spec crosses in one call: start from [`World.SpecOf`](abyss.core.world.md#specof) and change what you mean to. A material read from a file stops being the file's: [`World.PathOf`](abyss.core.world.md#pathof-3) answers empty, so a scene records the numbers, and a load still waiting is canceled so it cannot undo the edit.

### CopyMaterial

```csharp
public MaterialId CopyMaterial(MaterialId material)
```

Makes a material that starts as a copy of another, sharing its textures, so one entity can look different: every entity drawn with a material shares it, so [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) changes them all. A copy of a file's material keeps the file's path until it is changed.

**Parameters**

- `material`: The material to copy.

**Returns** The copy's id.

**Exceptions**

- `AbyssException`: No material has that id, or it was released and is gone.

```csharp
MaterialId shared = context.Assets.MaterialOf(cube)!.Value;
MaterialId mine = context.Assets.CopyMaterial(shared);
context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { Red = 1, Green = 0.2f, Blue = 0.2f });
context.Commands.SetMaterial(cube, mine);
context.Assets.Release(mine);   // the cube keeps it, and it goes when the cube does
```

### MeshCarried

```csharp
public MeshId? MeshCarried(ulong entity)
```

What mesh an entity carries, material or no material, or `null` if it carries no `Mesh3d`: `default`, 0, for one holding a mesh the engine did not make, or none - as one added from Add Component holds.

**Parameters**

- `entity`

### MeshGeometry

```csharp
public MeshGeometry? MeshGeometry(MeshId mesh)
```

A mesh's corners and its triangles, three indices into them each, as the engine holds it, imported or made: what a collider of it is made of. `null` for a mesh not loaded yet, not drawn as a list of triangles, or whose data went to the renderer alone.

**Parameters**

- `mesh`

**Exceptions**

- `AbyssException`: The id names no mesh.

### MaterialOf

```csharp
public MaterialId? MaterialOf(ulong entity)
```

What material an entity is drawn with, mesh or no mesh, or `null` if it has none or one the engine did not make; see [`World.MeshOf`](abyss.core.world.md#meshof).

**Parameters**

- `entity`

### CreateRenderTexture

```csharp
public ImageId CreateRenderTexture(int width, int height, bool hdr = false, bool mipmaps = false)
```

Makes a render texture with no file: a picture a camera draws into, given to it with [`WorldCameras.SetTexture`](abyss.core.worldcameras.md#settexture), which a material, a UI image or a sprite shows as it shows any image - a picture-in-picture, a split screen, a portrait. Empty until a camera draws into it. A `.rtex` file makes one the editor can name in a material and a camera's Target Texture.

**Parameters**

- `width`: Pixels across, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `height`: Pixels down, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `hdr`: Whether it holds colors brighter than white, 16 bits a channel; 8 bits a channel in sRGB otherwise.
- `mipmaps`: Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth where it is shown small or far away; 16 bits a channel then.

**Exceptions**

- `AbyssException`: A side is zero or larger than [`Assets.LargestImage`](abyss.core.assets.md#largestimage).

### ReloadRenderTexture

```csharp
public void ReloadRenderTexture(string path)
```

Reads a render texture's `.rtex` file again, its picture made again in place for everything showing it.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The path is not a render texture's, or it cannot be read; the picture made before is kept.

What the editor does when it saves one. One nothing has loaded yet is left to be read when something does.

### CreateImage

```csharp
public ImageId CreateImage(int width, int height, ReadOnlySpan<byte> rgba, ImageColor color = Srgb)
```

Makes an image from 8-bit RGBA pixels, row by row from the top left: a picture a game draws itself, an ordinary image a material can take, changed in place by [`UpdateImage`](abyss.core.world.md#updateimage). The pixels are copied.

**Parameters**

- `width`: Pixels across, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `height`: Pixels down, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `rgba`: Four bytes a pixel: red, green, blue, alpha.
- `color`: Whether the numbers are colors somebody sees or data.

**Exceptions**

- `AbyssException`: The pixels are not four bytes for each of `width` by `height`, or a side is zero or larger than [`Assets.LargestImage`](abyss.core.assets.md#largestimage).

### UpdateImage

```csharp
public void UpdateImage(ImageId image, int width, int height, ReadOnlySpan<byte> rgba)
```

Gives an image new 8-bit RGBA pixels, in place, for every material using it. The size may change; its color space and how it is drawn ([`World.SetImageSampling`](abyss.core.world.md#setimagesampling)) stay, mipmaps made again. An image read from a file stops being the file's: [`World.PathOf`](abyss.core.world.md#pathof-1) answers empty.

**Parameters**

- `image`
- `width`
- `height`
- `rgba`

**Exceptions**

- `AbyssException`: The pixels are not a whole image of that size, no image has that id, or it is a file still being read, whose bytes would land on top of these a frame later.

### SetImageSampling

```csharp
public void SetImageSampling(ImageId image, ImageSampling sampling)
```

Tells an image made from pixels how to be drawn: its filter and wrap, and mipmaps made of its pixels - each the average of the two by two above it, in light, weighted by how much shows, so a cut-out's clear texels do not darken its edges. Kept for every pixels [`UpdateImage`](abyss.core.world.md#updateimage) gives it after, its mipmaps made of them again; an image made from pixels starts blended, tiled and with no mipmaps.

**Parameters**

- `image`
- `sampling`

**Exceptions**

- `AbyssException`: No image has that id, it is a file still being read, it was read from a file (whose import settings say how it is drawn), or the filter, wrap or anisotropy is none there is.

### PixelsOf

```csharp
public ImagePixels PixelsOf(ImageId image)
```

An image's pixels, its first level, four bytes a texel: a texture a game composes into another, or reads a map out of. A compressed import is decoded from its blocks, so what is read is what is drawn, in the editor and in a built game alike - import a texture Uncompressed to read the very pixels it was painted with. One channel reads as its red.

**Parameters**

- `image`

**Exceptions**

- `AbyssException`: No image has that id, or it is still being read - await [`GameCode.Loaded`](abyss.core.gamecode.md#loaded-3) first.

### Release

```csharp
public void Release(MeshId mesh)
```

Lets go of a mesh: the world stops keeping it, and it goes as the frame ends once nothing is drawn with it, after which its id is refused and [`World.StateOf`](abyss.core.world.md#stateof-3) says [`AssetState.Unloaded`](abyss.core.assetstate.md). So a level lets go of what it loaded, and what another draws stays.

**Parameters**

- `mesh`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### Release

```csharp
public void Release(MaterialId material)
```

Lets go of a material, which stays while anything is drawn with it ([`World.Release`](abyss.core.world.md#release-1)): a copy put on an entity and let go of at once goes with the entity. See [`World.CopyMaterial`](abyss.core.world.md#copymaterial).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### Release

```csharp
public void Release(ImageId image)
```

Lets go of an image: it stays while a material uses it. See [`World.Release`](abyss.core.world.md#release-1).

**Parameters**

- `image`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### NameMesh

```csharp
public void NameMesh(string name, MeshId mesh)
```

Gives a mesh a name, by which a scene refers to it from outside this process: a mesh made by code is in no file and its id means nothing elsewhere, so whoever assembles the world supplies it by name.

**Parameters**

- `name`
- `mesh`

**Exceptions**

- `AbyssException`: No mesh has that id, or the name is empty, or it is one of the engine's own primitives' names - `Cube`, `Sphere`, `Capsule`, `Cylinder`, `Plane`, `Quad` - which a scene finds the engine's by ([`World.MeshByName`](abyss.core.world.md#meshbyname)).

### MeshByName

```csharp
public MeshId? MeshByName(string name)
```

The mesh a name refers to, or `null`, which a scene's load reports. The engine's primitives, `Cube`, `Sphere`, `Capsule`, `Cylinder`, `Plane` and `Quad`, are always given in a world with assets, so a scene naming one opens anywhere.

**Parameters**

- `name`

### NameOfMesh

```csharp
public string? NameOfMesh(MeshId mesh)
```

What a mesh is called, or `null` if nothing named it.

**Parameters**

- `mesh`

### ImageByName

```csharp
public ImageId? ImageByName(string name)
```

The image of one of the engine's shapes, `Square`, `Circle`, `Capsule`, `Triangle` or `Hexagon`, white and 128 pixels across, made when first asked for; `null` for any other name.

**Parameters**

- `name`

### NameOfImage

```csharp
public string? NameOfImage(ImageId image)
```

What an image is called - the name of the engine's shape it is - or `null`.

**Parameters**

- `image`

### SpriteImage

```csharp
public ImageId? SpriteImage(ulong entity)
```

What image an entity's sprite draws, or `null` if it carries no `Sprite`: `default`, 0, for none, and for one the engine did not make or read.

**Parameters**

- `entity`

### SpriteSize

```csharp
public Vector2? SpriteSize(ulong entity)
```

The size an entity's sprite takes from its image, in world units, whatever size it is given - the pixels of its rectangle of the image, its cell of an atlas, or the whole image, over the image's Pixels Per Unit; zero for an image not read yet - or `null` if it carries no `Sprite`.

**Parameters**

- `entity`

### SetSpriteImage

```csharp
public bool SetSpriteImage(ulong entity, ImageId image)
```

Has an entity's sprite draw `image`, `default` for none, giving it a `Sprite` if it carries none; the sprite's color, size and the rest stay. False where the entity is gone.

**Parameters**

- `entity`
- `image`

### UseSpriteSheet

```csharp
public void UseSpriteSheet(string path, string? json)
```

Gives the world the slices of the image at `path`, as [`SpriteSheet.EngineJson`](abyss.core.spritesheet.md#enginejson) writes them, or takes them away with null: every sprite drawing one moved to where its slice now is, or drawing the whole image where it is gone, and a sprite waiting for them given its slice.

**Parameters**

- `path`: The image, by its path under the asset root.
- `json`: Its slices, or null for none.

**Exceptions**

- `AbyssException`: The slices cannot be read; the world keeps what it had.

### LoadAudioClip

```csharp
public AudioClipId LoadAudioClip(string path)
```

Starts loading the sound clip at `path` and returns the id it will be known by: read off the frame, kept as its import settings say, and played as soon as it is asked, starting once it has landed.

**Parameters**

- `path`: The clip's path under the asset root: `audio/hit.wav`.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path leaves the asset root.

The same path again is the same id, held once more; each load is let go of with [`World.Release`](abyss.core.world.md#release-4). [`World.StateOf`](abyss.core.world.md#stateof-5) says whether it has landed, and failed for a file that is not there or is no sound, which the log says.

### LoadAudioFile

```csharp
public AudioClipId LoadAudioFile(string file)
```

Starts loading the sound in `file`, a file anywhere and no asset of the game's, and returns a new id for it: a sound the editor plays, as one of a store's it fetched.

**Parameters**

- `file`: The file's whole path: a WAV, OGG Vorbis, MP3 or FLAC.

**Exceptions**

- `AbyssException`: Assets are not enabled, or in a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

It is streamed from the file as it plays, so the file must stay until the clip is let go of with [`World.Release`](abyss.core.world.md#release-4). Each call is a load of its own. [`World.StateOf`](abyss.core.world.md#stateof-5) says failed for a file that is not there or is no sound, which the log says.

### LoadAudioClip

```csharp
public AudioClipId LoadAudioClip(AudioAddress clip)
```

Starts loading a sound clip by its key - `Addresses.Audio.Hit` - found by its identity wherever it is, then by its address.

**Parameters**

- `clip`: The key the build wrote for an addressable sound.

### LoadAudioClip

```csharp
public AudioClipId LoadAudioClip(AudioClipRef clip)
```

Starts loading the sound clip a component names, found by its identity wherever it is. See [`World.LoadAudioClip`](abyss.core.world.md#loadaudioclip).

**Parameters**

- `clip`: What the component holds: a sound clip's identity.

**Exceptions**

- `ArgumentException`: It names no clip.

### StateOf

```csharp
public AssetState StateOf(AudioClipId clip)
```

How far along a clip's load is.

**Parameters**

- `clip`

### InfoOf

```csharp
public (TimeSpan Duration, AudioLoadType? Kept)? InfoOf(AudioClipId clip)
```

How long a clip plays, at its own pitch, and how it is kept, once it has landed; null while it is on its way, and a kept load type of null for a clip that could not be read.

**Parameters**

- `clip`

**Exceptions**

- `AbyssException`: The id names no clip.

### PathOf

```csharp
public string PathOf(AudioClipId clip)
```

What a clip was loaded by: its path.

**Parameters**

- `clip`

**Exceptions**

- `AbyssException`: The world never gave out that id, or it has gone.

### Release

```csharp
public void Release(AudioClipId clip)
```

Lets go of one load of a clip; what plays it plays it on, and it goes once nothing holds it.

**Parameters**

- `clip`

### UseAudioMix

```csharp
public void UseAudioMix(AudioMix mix)
```

Plays the game's mix from the next frame, dropping what code changed in the previous one: what the editor sends as the Audio tab changes, and a game as it starts. A world with no sound plays none.

**Parameters**

- `mix`

**Exceptions**

- `AbyssException`: The engine cannot use the mix, saying why.

### UseAudioSettings

```csharp
public void UseAudioSettings(string path, AudioSettings settings)
```

Says what the project's clip at `path` is played with, as its import settings say: what the editor tells the world it plays a project in. A clip loaded already is read again with them. A clip in a pack is played with the settings it was packed with.

**Parameters**

- `path`
- `settings`

**Exceptions**

- `AbyssException`: The path leaves the asset root, or the settings say what the engine does not have.

### UseImportedAudio

```csharp
public void UseImportedAudio(string path, string? artifact)
```

Says the project's clip at `path` is read from its import at `artifact`, in place of its file, or from its file again for null: every load of the path reads it, and a clip loaded already is read again from it, under the id it has. A sound of it playing on goes on as it began.

**Parameters**

- `path`: The clip, by its path under the asset root.
- `artifact`: The import, its whole path; null to read the clip's file again.

**Exceptions**

- `AbyssException`: The path leaves the asset root.

### Bakers

```csharp
public IReadOnlyList<BakerInfo> Bakers()
```

The bakers the plugins registered, as the editor knows them, in the order they were.

### WantBaked

```csharp
public void WantBaked(MeshId mesh, string baker)
```

Asks the editor to tick the model `mesh` is a part of for `baker`, which bakes it as it is imported: what a plugin does as a collider of the mesh is added. Nothing for a mesh of no model's - made by code, or a primitive - or one asked for already. Engine thread.

**Parameters**

- `mesh`
- `baker`

### BakesWanted

```csharp
public IReadOnlyList<BakeWanted> BakesWanted(int from)
```

The models plugins asked to be baked ([`World.WantBaked`](abyss.core.world.md#wantbaked)), from the `from`th on: what the editor takes and ticks.

**Parameters**

- `from`

### BakeModel

```csharp
public Task BakeModel(string artifact, IReadOnlyList<string> bakers, Action<BakeLanded> done)
```

Bakes the imported model `artifact` by each baker named, in the background: each of its meshes of triangles read out of the import and handed to the baker, and what it made written beside the import ([`ModelImporter.BakedOf`](abyss.core.modelimporter.md#bakedof)); then `done` told what each made, on that thread. A baker no plugin registered is left out. Engine thread.

**Parameters**

- `artifact`: The model's import, its whole path.
- `bakers`: The bakers' names.
- `done`: Told what was baked, on the thread that baked it.

**Returns** The bake, under way.

### Baked

```csharp
public byte[]? Baked(MeshId mesh, string baker)
```

What `baker` baked of `mesh` as the editor imported its model - from the packs mounted, in a built game, or from beside the model's import - as the baker gave it; null for a mesh of no model's, or one not baked.

**Parameters**

- `mesh`
- `baker`

### ForgetBaked

```csharp
public void ForgetBaked(string model)
```

Lets go of what has been read of a model's bakes, which the editor has just baked again.

**Parameters**

- `model`: The model, by its path under the asset root.

### BlendShapes

```csharp
public BlendShapes BlendShapes(ulong entity)
```

The blend shapes of the meshes at and under `entity`, to set and read their weights by their keys: `world.BlendShapes(face)[Addresses.Face.BlendShapes.Smile] = 1f`.

**Parameters**

- `entity`

### BlendShapeNames

```csharp
public IReadOnlyList<string> BlendShapeNames(ulong entity)
```

The names of the blend shapes of the mesh a node carrying weights is drawn with, in their order, which its list's weights are in; none for an entity carrying none, or whose mesh is not there yet.

**Parameters**

- `entity`

### BlendShapeRanges

```csharp
public IReadOnlyList<(float Low, float High)> BlendShapeRanges(ulong entity)
```

The weights each blend shape of the mesh a node carrying weights is drawn with reaches from and to, in the order of [`World.BlendShapeNames`](abyss.core.world.md#blendshapenames): 0 to 1 for a shape of its own, and -1 to 1 for an FBX shape with in-betweens out to -1 and to 1. A script can go on past either.

**Parameters**

- `entity`

### PoseBlendShapes

```csharp
public bool PoseBlendShapes(ulong entity, ClipId clip, float time)
```

Shows the weights `clip`'s curves give the blend shapes of the meshes under the animator `entity` `time` seconds in, in what is drawn alone, as the Animation window's playhead shows them: their lists, which a scene saves, stay as they are. Shown until [`World.EndBlendShapePose`](abyss.core.world.md#endblendshapepose), or a list changing. False where the clip sets no shape.

**Parameters**

- `entity`
- `clip`
- `time`

### EndBlendShapePose

```csharp
public void EndBlendShapePose(ulong entity)
```

Lets go of what [`World.PoseBlendShapes`](abyss.core.world.md#poseblendshapes) showed under `entity`: each mesh drawn with its list's weights again.

**Parameters**

- `entity`

### ScreenToWorld

```csharp
public Vector2? ScreenToWorld(ulong camera, Vector2 screen)
```

The point of the world on the XY plane under `screen`, in logical pixels from the top left of where `camera` draws - its window, as [`InputState.CursorX`](abyss.core.inputstate.md#cursorx) and [`InputState.CursorY`](abyss.core.inputstate.md#cursory) measure - or null where it sees none there. A Pixel Perfect Camera's point goes through its enlargement, so what is under the pointer is found whether the camera draws small or not.

**Parameters**

- `camera`: The camera, by its entity.
- `screen`: The point, in logical pixels from the top left.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that pack no entity, and `AbyssStatus.InvalidProjection` for a point that is not one.

### ScreenRay

```csharp
public Ray3D? ScreenRay(ulong camera, Vector2 screen)
```

The ray `camera` sees along through `screen`, in logical pixels from the top left of where it draws, as [`InputState.CursorX`](abyss.core.inputstate.md#cursorx) and [`InputState.CursorY`](abyss.core.inputstate.md#cursory) measure the pointer; null where it sees nothing through it. What is under the pointer in a 3D world is what the ray meets first: cast it into the world's colliders, `Physics3D.Raycast(ray.Origin, ray.Direction)`. Through a Pixel Perfect Camera's enlargement, as [`World.ScreenToWorld`](abyss.core.world.md#screentoworld).

**Parameters**

- `camera`: The camera, by its entity.
- `screen`: The point, in logical pixels from the top left.

**Exceptions**

- `AbyssException`: As [`World.ScreenToWorld`](abyss.core.world.md#screentoworld) says.

### WorldToScreen

```csharp
public Vector2? WorldToScreen(ulong camera, Vector3 point)
```

Where the world's `point` is drawn, in logical pixels from the top left of where `camera` draws, or null where it does not see it: through a Pixel Perfect Camera's enlargement, as [`World.ScreenToWorld`](abyss.core.world.md#screentoworld).

**Parameters**

- `camera`: The camera, by its entity.
- `point`: The point of the world.

**Exceptions**

- `AbyssException`: As [`World.ScreenToWorld`](abyss.core.world.md#screentoworld) says.

### SetCameraProjection

```csharp
public void SetCameraProjection(in SceneProjection projection)
```

Has the engine's camera project as the Scene panel asks: in perspective, or orthographic for a field of view of zero. Writes nothing where it projects so already, so it may be asked every frame.

**Parameters**

- `projection`

**Exceptions**

- `AbyssException`: `AbyssStatus.NoRenderer` where nothing renders, and `AbyssStatus.InvalidProjection` for a projection that projects nothing.

### SetProjection

```csharp
public void SetProjection(ulong camera, in SceneProjection projection)
```

Has a camera of the game's - a scene's camera, an entity with a `Camera3d` or `Camera2d` - project as `projection` says: its field of view, where it stops drawing near and far, or orthographic for a field of view of zero. `world.SetProjection(camera, SceneProjection.Perspective(70f, 0.05f, 600f))`. Writes nothing where it projects so already, so it may be asked every frame.

**Parameters**

- `camera`
- `projection`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidProjection` for an entity that is no camera, or a projection that projects nothing: a field of view not between 0 and 180 degrees, a perspective near plane at or behind the camera, a far plane no further than the near one.

### ProjectionOf

```csharp
public SceneProjection ProjectionOf(ulong camera)
```

How a camera of the game's projects; see [`World.SetProjection`](abyss.core.world.md#setprojection).

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidProjection` for an entity that is no camera.

### SetCameraViewport

```csharp
public void SetCameraViewport((uint X, uint Y, uint Width, uint Height)? rect)
```

Confines the engine's camera to a rectangle of the window, or fills the window: what puts the game in the space an editor's panels leave rather than behind them. The interface still draws over the whole window.

**Parameters**

- `rect`: Where the game is drawn, in physical pixels (a caller laying out in logical ones converts with [`World.WindowSize`](abyss.core.world.md#windowsize)'s scale), or null to fill the window. One with no pixels is refused.

### Children

```csharp
public ComponentLayout Children()
```

Bevy's `Children`: the entities under an entity, which Bevy keeps as each child's parent is set. A system reads a row's as a [`ChildrenView`](abyss.core.childrenview.md), its term this one's [`ComponentLayout.Read`](abyss.core.componentlayout.md#read); an entity with no children carries none.

### Name

```csharp
public ComponentLayout Name()
```

Bevy's `Name`: what an entity is called. A system reads a row's as a [`NameView`](abyss.core.nameview.md), its term this one's [`ComponentLayout.Read`](abyss.core.componentlayout.md#read); an entity nothing named carries none. See [`World.EntityName`](abyss.core.world.md#entityname).

### ChildrenOf

```csharp
public ulong[] ChildrenOf(ulong entity)
```

The entities under `entity`, in the order the hierarchy lists them; empty for one with none.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The world does not hold that entity.

A system reads them a row at a time instead, as a [`ChildrenView`](abyss.core.childrenview.md).

### HintsInEditor

```csharp
public IReadOnlyList<FieldHint> HintsInEditor(ComponentId component, IReadOnlyList<FieldHint> hints)
```

`hints`, `component`'s, with the names plugins have the Inspector offer for its fields as their choices: each name's place its number ([`ChoicesInEditor<T>`](abyss.core.schedule.md#choicesineditort)), or for a mask its bit, ticked ([`MaskInEditor<T>`](abyss.core.schedule.md#maskineditort)); the same hints where none do. What the editor asks as it reads an entity. Engine thread.

**Parameters**

- `component`
- `hints`

### SetClouds

```csharp
public void SetClouds(ulong camera, CameraClouds? clouds)
```

Gives a camera of the game's - a scene's camera - the clouds `clouds` says, keeping the textures they have, or takes its clouds away for null. Writes nothing where it has those clouds already, so it may be asked every frame: a sky clouding over, say.

**Parameters**

- `camera`
- `clouds`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidClouds` for an entity that is no camera, a share outside 0 to 1, a density, size or fade distance not above 0, a top not above the bottom, a band below 0 or above 100,000 meters, a quality that names none, or a number that is not one.

### CloudsOf

```csharp
public CameraClouds? CloudsOf(ulong camera)
```

The clouds a camera of the game's has; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidClouds` for an entity that is no camera.

### ReloadController

```csharp
public void ReloadController(string path)
```

Reads an animator controller again for every animator naming it, what each plays kept by its name.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The path is not a controller file's, or it cannot be read; the one read before is kept.

What the editor does when a controller file is saved. One no animator has named yet is left to be read when one does.

### PackController

```csharp
public byte[] PackController(string path)
```

What a built game reads of an animator controller: each clip named where its model is now, and no JSON.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The path is not a controller file's, or it cannot be read.

### CheckCondition

```csharp
public ConditionMistake? CheckCondition(string text)
```

The mistake in a controller state's condition in this world, or null for none: a character it cannot have, something missing or left over, a field no component has, a number where true or false goes. An empty one always holds.

**Parameters**

- `text`

### ConditionFields

```csharp
public IReadOnlyList<ConditionField> ConditionFields()
```

Every field a controller state's condition can read: a game's own components' first, then the engine's, each in the order of their names.

### LayersOf

```csharp
public IReadOnlyList<LayerRun> LayersOf(ulong entity)
```

What an animator plays, layer by layer, as its controller runs it; none for an animator no controller runs, or not run yet.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is not there, or has no animator.

### RegisterDataAsset\<T\>

```csharp
public ComponentType<T> RegisterDataAsset<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string name, string title, string menu, in T start) where T : unmanaged
```

Registers a kind of data asset: as a component nothing carries, so its fields are described and shown as a component's are, and listed among the world's [`World.DataAssetTypes`](abyss.core.world.md#dataassettypes). What the generator behind [`DataAssetAttribute`](abyss.core.dataassetattribute.md) calls; a game's or a package's registration calls that. The same struct again is the registration it had.

**Type parameters**

- `T`: The struct.

**Parameters**

- `fields`: Where its fields are, measured.
- `hints`: What its fields' attributes say of showing them.
- `name`: Its full name, which a file names it by and its component is registered by.
- `title`: Its name, which Create offers.
- `menu`: Where Create offers it, its parts joined by `/`; empty for Create itself.
- `start`: What one starts as.

**Returns** The struct, as a component of this world.

### DataAssetTypes

```csharp
public IReadOnlyList<DataAssetType> DataAssetTypes()
```

The kinds of data asset code declares, described for an editor, in the order of where Create offers them.

### Data\<T\>

```csharp
public T Data<T>(AssetRef<T> asset) where T : unmanaged
```

The data asset `asset` names, read the first time it is asked for - from the pack the game plays from, or its file - and kept: a copy of its struct.

**Type parameters**

- `T`

**Parameters**

- `asset`

**Exceptions**

- `InvalidOperationException`: `T` is no kind of data asset registered here, or the asset is another kind, or cannot be read.
- `KeyNotFoundException`: It names nothing, or nothing the game has.

Safe from any system, parallel ones included: a read is made once, under the world's assets. A field its file cannot say is what it starts as, and said once in the log.

### TryData\<T\>

```csharp
public bool TryData<T>(AssetRef<T> asset, out T value) where T : unmanaged
```

The data asset `asset` names, as [`World.Data`](abyss.core.world.md#datat) reads it; false where it names nothing or nothing that can be read.

**Type parameters**

- `T`

**Parameters**

- `asset`
- `value`

### Data\<T\>

```csharp
public T Data<T>(DataAddress<T> key) where T : unmanaged
```

The data asset a key names, `Addresses.Items.Data.Sword`, read the first time it is asked for and kept, as [`World.Data`](abyss.core.world.md#datat) reads one: a copy of its struct.

**Type parameters**

- `T`

**Parameters**

- `key`

**Exceptions**

- `InvalidOperationException`: `T` is no kind of data asset registered here, or the asset is another kind, or cannot be read.
- `KeyNotFoundException`: It names nothing the game has.

Safe from any system, parallel ones included.

### TryData\<T\>

```csharp
public bool TryData<T>(DataAddress<T> key, out T value) where T : unmanaged
```

The data asset a key names, as [`World.Data`](abyss.core.world.md#datat-1) reads it; false where it names nothing or nothing that can be read.

**Type parameters**

- `T`

**Parameters**

- `key`
- `value`

### UseImportedData

```csharp
public void UseImportedData(string path, string artifact)
```

Says the data asset an import made, `items.csv#Sword`, is kept at `artifact`, a `.asset` file: what a read of it reads, read again where it has been. Said of the file's own path too for the first thing its import made. The editor's, as each import lands.

**Parameters**

- `path`: What it is named: `items.csv#Sword`, or the file's own path.
- `artifact`: The whole path of the file it is kept in.

### ForgetData

```csharp
public void ForgetData(AssetGuid id)
```

Has the next [`World.Data`](abyss.core.world.md#datat) of the asset `id` read it again: what the editor does as its file changes.

**Parameters**

- `id`

### ForgetData

```csharp
public void ForgetData()
```

Has the next [`World.Data`](abyss.core.world.md#datat) of every asset read it again.

### SceneEditBytes

```csharp
public byte[]? SceneEditBytes(ulong entity, ComponentId component)
```

The bytes of `component` on `entity` as they are now, for the editor to edit in its Scene view: null where it edits no such component there, or the entity carries none. Engine thread.

**Parameters**

- `entity`
- `component`

### SceneHandles

```csharp
public bool SceneHandles(ulong entity, ComponentId component, ReadOnlySpan<byte> bytes, SceneEditHandles handles)
```

Says the handles of `component`, as `bytes` hold it, into `handles`, emptied first, as its plugin says ([`Schedule.EditInScene`](abyss.core.schedule.md#editinscenet)): false where none says, or it threw, which is logged. Engine thread.

**Parameters**

- `entity`
- `component`
- `bytes`
- `handles`

### SceneEdited

```csharp
public byte[]? SceneEdited(ulong entity, ComponentId component, ReadOnlySpan<byte> from, in SceneEdit edit)
```

`component` as `from` holds it, changed as its plugin says `edit` changes it ([`Schedule.EditInScene`](abyss.core.schedule.md#editinscenet)), and nothing written: null where none says, or it threw, which is logged. Engine thread.

**Parameters**

- `entity`
- `component`
- `from`
- `edit`

### RunTool

```csharp
public bool RunTool(EditorMenuItem item)
```

Runs a plugin's Tools command; one that throws is said in the logs. Engine thread.

**Parameters**

- `item`

**Returns** Whether it ran through.

### RunCommand

```csharp
public bool RunCommand(string name, Action<World> run)
```

Runs a plugin's command called `name` - a Tools item's, or a window's ([`Command`](abyss.core.editorui.md#command)); one that throws is said in the logs. Engine thread.

**Parameters**

- `name`
- `run`

**Returns** Whether it ran through.

### RunComponentItem

```csharp
public (byte[] Before, byte[] After)? RunComponentItem(EditorMenuItem item, ulong entity)
```

Has a plugin's item change the component it is on the menu of, on `entity`: the component's bytes before and after, for the step of the undo; null where it is no component's item, or it threw, which is said in the logs and leaves the component as it was. Engine thread.

**Parameters**

- `item`
- `entity`

**Exceptions**

- `AbyssException`: The entity is gone, or does not carry the component.

### ShowEditorWindow

```csharp
public bool ShowEditorWindow(Type plugin, string path)
```

Opens the window `plugin` gave the editor at `path`, or brings it forward where it is open, as its Window menu item does: for a plugin's code that needs the person at the editor to answer there, as a test store does when the game buys. A game on its own has no editor, and no window to show.

**Parameters**

- `plugin`: The plugin whose [`IPlugin.Build`](abyss.core.iplugin.md#build) gave it.
- `path`: Its path, as it was given.

**Returns** Whether such a window was given; false where none was, as in a game on its own.

Engine thread. Shown as the editor next reads the windows, before its next frame's panels.

### TakeEditorWindowsToShow

```csharp
public IReadOnlyList<EditorWindowItem> TakeEditorWindowsToShow()
```

The windows [`ShowEditorWindow`](abyss.core.world.md#showeditorwindow) asked for since this was last called, in the order they were asked for: the editor's to open. Each is handed over once.

### DrawEditorWindow

```csharp
public bool DrawEditorWindow(EditorWindowItem window, EditorUi ui, byte[] state)
```

Draws a plugin's window with `ui`, its state the bytes of `state`, which are left as its state is after. One that throws is said in the logs, once until it draws again. Engine thread, while the editor's panels are drawn.

**Parameters**

- `window`
- `ui`
- `state`

**Returns** Whether it drew through; false where it threw.

**Exceptions**

- `ArgumentException`: `state` is not as long as its state.

### RegisterWindowState\<T\>

```csharp
public ComponentType<T> RegisterWindowState<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string name, in T start) where T : unmanaged
```

Registers a window's state struct: as a component nothing carries, so its fields are described and shown as a component's are. What the generator behind [`WindowStateAttribute`](abyss.core.windowstateattribute.md) calls; a game's or a package's registration calls that.

**Type parameters**

- `T`: The struct.

**Parameters**

- `fields`: Where its fields are, measured.
- `hints`: What its fields' attributes say of showing them.
- `name`: Its full name, which its component is registered by.
- `start`: What it starts as.

**Returns** The struct, as a component of this world.

The same struct again is the registration it had.

### EditorWindowStateOf

```csharp
public SettingsType? EditorWindowStateOf(ComponentId component)
```

A window's state struct, described: its fields, how to show them and what it starts as, kept as a project's settings are ([`ProjectSettingsFile`](abyss.core.projectsettingsfile.md)); null where `component` is none.

**Parameters**

- `component`

### TryRead\<T\>

```csharp
public bool TryRead<T>(ulong entity, out T value) where T : unmanaged
```

Copies `entity`'s component `T` into `value`, in one call into the engine: `false`, and the default, where the entity is gone or carries no `T`, or is no entity at all, such as an empty [`EntityRef`](abyss.core.entityref.md)'s.

**Type parameters**

- `T`: A component declared from C\#, or the engine's [`Transform`](abyss.core.transform.md) or [`GlobalTransform`](abyss.core.globaltransform.md).

**Parameters**

- `entity`
- `value`

**Exceptions**

- `InvalidOperationException`: `T` is no component of this world's.

```csharp
if (world.TryRead(turret.Target.Entity, out GlobalTransform target))
{
    Vector3 toward = target.Translation.AsVector3() - here;
}
```

### Write\<T\>

```csharp
public bool Write<T>(ulong entity, in T value) where T : unmanaged
```

Writes `value` as `entity`'s component `T`, at once, in one call into the engine, which systems after this one see as changed: `false`, and nothing written, where the entity is gone or carries no `T`.

**Type parameters**

- `T`: A component declared from C\#, or the engine's [`Transform`](abyss.core.transform.md) or [`GlobalTransform`](abyss.core.globaltransform.md).

**Parameters**

- `entity`
- `value`

**Exceptions**

- `InvalidOperationException`: `T` is no component of this world's.

A component declared from C\# is written whole. Of the engine's, a [`Transform`](abyss.core.transform.md) is written field by field; a [`GlobalTransform`](abyss.core.globaltransform.md) is Bevy's to work out from transforms, so one written is replaced at the next frame.

### Repoint

```csharp
public int Repoint(IReadOnlyList<(ulong Was, ulong Is)> back, IReadOnlyCollection<ulong>? within = null)
```

Points every [`EntityRef`](abyss.core.entityref.md) naming an entity that came back as another at the one it is now: what Stop and an undo putting back what was deleted do with what came back, since a C\# component comes back as its bytes, the numbers in it as they were. A Rust component's field naming an entity (`abyss_core::hint::EntitySlot`) is pointed as a C\# one's is.

**Parameters**

- `back`: Each entity that came back, as its old number and its new one.
- `within`: Only the fields of these entities, or every entity's for null: the copies a duplicate made, which name each other where the originals did, while what names an original still does.

**Returns** How many fields it pointed elsewhere.

### SetActive

```csharp
public bool SetActive(ulong entity, bool active)
```

Switches an entity on or off, and everything under it with it: off is Bevy's `Disabled`, which no query sees unless it asks, so nothing updates or draws it, and `DisabledByParent` on each descendant. Structural.

**Parameters**

- `entity`: The entity to switch.
- `active`: On, or off.

**Returns** Whether that changed anything: false when it was already so.

**Exceptions**

- `AbyssException`: The entity is gone.

### IsActiveSelf

```csharp
public bool IsActiveSelf(ulong entity)
```

Whether the entity itself is switched on, whatever is above it. What its checkbox shows.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone.

### IsActiveInHierarchy

```csharp
public bool IsActiveInHierarchy(ulong entity)
```

Whether the entity is switched on and so is everything above it. Whether it is updated and drawn.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone.

### VisibilityOf

```csharp
public EntityVisibility? VisibilityOf(ulong entity)
```

Whether an entity is drawn, as Bevy's `Visibility` on it says: Inherited, Hidden or Visible; null for one that carries none, which Bevy draws as Inherited.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone.

### SetVisibility

```csharp
public bool SetVisibility(ulong entity, EntityVisibility? visibility)
```

Sets whether an entity is drawn: Bevy's `Visibility`, given it where it has none, or taken off for null. Hidden hides it and what under it is Inherited; Visible draws it under a hidden parent. Its systems still update it, unlike one switched off ([`World.SetActive`](abyss.core.world.md#setactive)).

**Parameters**

- `entity`: The entity.
- `visibility`: Whether it is drawn, or null to take its `Visibility` off.

**Returns** Whether that changed anything: false when it was already so.

**Exceptions**

- `AbyssException`: The entity is gone.

### HiddenBy

```csharp
public ulong? HiddenBy(ulong entity)
```

What above an entity hides it: the nearest set Hidden, unless one set Visible comes first; null where nothing above it does. Whatever the entity itself is set to.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone.

### Importers

```csharp
public IReadOnlyList<ImporterInfo> Importers()
```

The importers the plugins registered, in the order they were.

### ImportFile

```csharp
public Task ImportFile(FileImportJob job, Action<FileImportLanded> done)
```

Imports a file as `job` says, in the background: its importer run, each thing it made written where the job says; then `done` told what it came to, on that thread. An importer no plugin registered fails, saying so.

**Parameters**

- `job`
- `done`

**Returns** The import, under way.

### DrawImportSettings

```csharp
public bool DrawImportSettings(string importer, EditorUi ui, byte[] settings)
```

Draws a file's settings for the importer `importer` with `ui`, their bytes `settings`, which are left as they are after. One that throws is said in the logs. Engine thread, while the editor's panels are drawn.

**Parameters**

- `importer`
- `ui`
- `settings`

**Returns** Whether they were changed this frame.

### UseImportedFont

```csharp
public void UseImportedFont(string path, string artifact)
```

Says the font imported from the project's file `path` is kept at `artifact`: what a sheet's `@font-face` naming the file reads, read again where it has been. The editor's, as each import lands.

**Parameters**

- `path`
- `artifact`

### UseImportedMesh

```csharp
public void UseImportedMesh(string path, string artifact, string label)
```

Says the mesh an import made, loaded by `path` - `rocks.vox#Rock`, or the file's own path for the first thing its import made - is kept in the mesh file `artifact` under `label`: read out of it from now on, and read again where it is loaded. The editor's, as each import lands.

**Parameters**

- `path`
- `artifact`
- `label`

### UseImportedMaterial

```csharp
public void UseImportedMaterial(string path, string file)
```

Says the material an import made, loaded by `path`, is kept as the material file `file`: read as it says from now on, and read again where it is loaded. The editor's, as each import lands.

**Parameters**

- `path`
- `file`

### UseImportedClip

```csharp
public void UseImportedClip(string path, string file)
```

Says the clip an import made, loaded by `path` - `hero.ase#Walk`, or the file's own path for the first thing its import made - is kept as the clip file `file`: read from it from now on, and read again where it is loaded. The editor's, as each import lands.

**Parameters**

- `path`
- `file`

### WriteImportedPrefab

```csharp
public int WriteImportedPrefab(ImportedPrefab prefab, string path, string label, string artifact, AssetDatabase database)
```

Builds the prefab the import of `path` made under `label` in this world, where the game's components are registered, and writes it as a prefab's file to `artifact`: what [`PrefabFolder`](abyss.core.scenes.prefabfolder.md) reads for `path#label`. What is built is taken away again within the call, so no frame sees it. The editor's, as each import lands, after it has said where the import's meshes, materials and images are. Engine thread.

**Parameters**

- `prefab`: The prefab, as the importer described it.
- `path`: The imported file's path.
- `label`: The prefab's label.
- `artifact`: Where its file is written.
- `database`: What every file under the asset root is called.

**Returns** How many entities it has.

**Exceptions**

- `InvalidOperationException`: A component it carries is not registered in this world.
- `AbyssException`: What it is drawn with cannot be loaded, or an image has no slice of a name it gives.

### RegisterImportSettings\<T\>

```csharp
public ComponentType<T> RegisterImportSettings<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string name, in T start) where T : unmanaged
```

Registers an importer's settings struct: as a component nothing carries, so its fields are described, shown and kept as a component's are. What the generator behind [`ImportSettingsAttribute`](abyss.core.importsettingsattribute.md) calls; a game's or a package's registration calls that.

**Type parameters**

- `T`: The struct.

**Parameters**

- `fields`: Where its fields are, measured.
- `hints`: What its fields' attributes say of showing them.
- `name`: Its full name, which its component is registered by.
- `start`: What it starts as.

**Returns** The struct, as a component of this world.

The same struct again is the registration it had.

### ReadFile

```csharp
public byte[] ReadFile(FileRef file)
```

The file `file` names, as it is: from the pack the game plays from, which carries every file a scene's reference reaches, or from the project's folders while the game is edited or played from them. Read again each time it is asked for; what is made of it is the asker's to keep.

**Parameters**

- `file`

**Exceptions**

- `KeyNotFoundException`: It names nothing, or nothing the game has.

Safe from any system, parallel ones included: a read is made under the world's assets.

### SaveAssetFile

```csharp
public FileRef SaveAssetFile(string path, ReadOnlySpan<byte> bytes)
```

Writes `bytes` to the file `path` under the project's assets, its folders made where they are not there, and gives a reference to it: what a plugin bakes in the editor, a navmesh beside its scene. The file keeps its identity when it is written again.

**Parameters**

- `path`: Where, relative to the assets, with forward slashes: `scenes/Level1/Ground.abynav`.
- `bytes`: What it holds.

**Exceptions**

- `InvalidOperationException`: No project is open, whose assets it would be among.
- `ArgumentException`: The path leaves the assets.

The project is scanned again, so the new file has its identity at once. Engine thread.

### TryReadFile

```csharp
public bool TryReadFile(FileRef file, out byte[] bytes)
```

The file `file` names, as [`World.ReadFile`](abyss.core.world.md#readfile) reads it; false where it names nothing the game has.

**Parameters**

- `file`
- `bytes`

### SetFog

```csharp
public void SetFog(ulong camera, CameraFog? fog)
```

Fogs a camera of the game's - a scene's camera - as `fog` says, or clears it of fog for null. Writes nothing where it is fogged so already, so it may be asked every frame: a fog that turns blue as the camera goes under water, say.

**Parameters**

- `camera`
- `fog`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidFog` for an entity that is no camera, or a fog that fogs nothing: a linear one whose end is not past its start or that starts behind the camera, a density not more than nothing, or a number that is not one.

### FogOf

```csharp
public CameraFog? FogOf(ulong camera)
```

How a camera of the game's is fogged; null where it is not.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidFog` for an entity that is no camera.

### StepAsync

```csharp
public void StepAsync(float delta, bool paused = false)
```

Moves a game's async code along, once a frame on the engine thread before the systems run: what it waits for that is over let go of, and what follows an await whose task has finished run. Its waits for frames and for seconds stand still while `paused`.

**Parameters**

- `delta`: The game's time the frame takes, in seconds.
- `paused`: Whether the game is paused.

### GameGizmos

```csharp
public int GameGizmos(ref GizmoSegment[]? buffer)
```

The lines a game's Rust last drew with Bevy's `Gizmos`, for the editor's Scene panel to draw. Written into `buffer`, which is made bigger when it is too small, so a caller asking every frame asks once a frame.

**Parameters**

- `buffer`: Where the lines are written; null is a buffer of none.

**Returns** How many lines there are, from the start of `buffer`.

See `abyss_core::game_gizmos`: a group switched off draws nothing, and while the game is paused what it drew last is kept.

### Select

```csharp
public int Select(ReadOnlySpan<ulong> picked, Span<ulong> kept)
```

Says which entities the editor has picked, for a game's systems to read: its Rust as the resource `EditorSelection`, its C\# as [`World.Selection`](abyss.core.world.md#selection). Those that are not in the world are left out, and each is said once.

**Parameters**

- `picked`: The entities picked, packed as the engine packs them, in the order they were picked.
- `kept`: Where those that are picked go: those in the world, each once, in that order. As long as `picked` at least.

**Returns** How many of them are picked, from the start of `kept`.

**Exceptions**

- `ArgumentException`: `kept` is shorter than `picked`.
- `AbyssException`: One of them is not an entity's bits at all; nothing is said then.

### SetUiReference

```csharp
public void SetUiReference(float width, float height, float matchHeight = 1, bool scaled = true)
```

Lays the game's interface out for a screen `width` by `height` pixels big, and scales it with the screen it is drawn to from there: matching its width at `matchHeight` zero, its height at one, and between them between.

**Parameters**

- `width`: The reference screen's width.
- `height`: The reference screen's height.
- `matchHeight`: Zero to one.
- `scaled`: Whether it is scaled at all; off, it is drawn at the window's own scale.

### SetUiGlass

```csharp
public void SetUiGlass(bool showsInterface)
```

Whether glass - an element whose `backdrop-filter` shows everything behind it - shows the interface under it as well as the scene, or the scene alone, which costs nothing more: a game's Player says at its start ([`PlayerSettings.GlassShowsInterface`](abyss.core.playersettings.md#glassshowsinterface)), and a game may change it as it plays, from a quality setting of its own.

**Parameters**

- `showsInterface`: Whether the interface under glass is shown; off, the scene alone.

### UiDropdownOptions

```csharp
public string[] UiDropdownOptions(ulong entity)
```

The words of each of a dropdown's options, in order: what an inspector lists its Picked from.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone, or is no dropdown.

### ReloadStyleSheet

```csharp
public void ReloadStyleSheet(string path)
```

Reads the stylesheet at `path`, under the assets folder, again, and restyles each document it styles: what the editor does as one is saved.

**Parameters**

- `path`

### DrawGameViewOverlays

```csharp
public void DrawGameViewOverlays(GameViewUi ui)
```

Draws every drawing plugins gave the Game view with `ui`, in the order they were given. One that throws is said in the logs, once until it draws again, and the rest are drawn. Engine thread, while the editor's panels are drawn.

**Parameters**

- `ui`

### SceneMarkers

```csharp
public SceneMarker[] SceneMarkers()
```

Every light and camera the editor's Scene panel marks, by entity, a light before a camera on one that is both.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Not the engine's own camera and light, nor anything hidden or switched off. See `abyss_core::gizmo`.

### SceneBones

```csharp
public SceneBone[] SceneBones()
```

Every joint of every skin the editor's Scene panel draws the bones of, each once, however many skins share it, by entity.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Not the engine's own skins, nor one hidden or switched off. See `abyss_core::gizmo`.

### Outline

```csharp
public int Outline(ReadOnlySpan<ulong> picked, in Lens lens, ref OutlineEdge[]? buffer)
```

The outline of what `picked` draws and of its descendants, as seen through `lens`: around the screen shape of each group, through whatever is in front. Written into `buffer`, which grows when too small, so a caller asking every frame allocates rarely.

**Parameters**

- `picked`: The selected entities, packed as the engine packs them.
- `lens`: How the view they are outlined in sees.
- `buffer`: Where the edges are written; null is an empty buffer.

**Returns** How many edges there are, from the start of `buffer`.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without editor-only features (`AbyssStatus.NotInBuiltGame`).

The descendants are every entity below the selection that is not selected itself; their edges are marked ([`OutlineEdge.Child`](abyss.core.outlineedge.md#child)) to be drawn in a second color. What is not drawn is not outlined. See `abyss_core::gizmo`.

### ReadInput

```csharp
public InputState ReadInput()
```

Reads the keyboard and mouse as the game has them into one snapshot, once a frame: reading it twice in a frame gives the same answer, as "pressed this frame" is Bevy's own bookkeeping. All zero with no window.

A game on its own has them all, its cursor in its window. A game the editor plays has them only while the Game view has them - none of the keys typed into the editor's fields - and its cursor where it is over the game's picture, in the game's logical pixels, as its input actions and [`PlayerInput.Pointer`](abyss.core.playerinput.md#pointer) do.

Read in a fixed step ([`GameTime.InFixedStep`](abyss.core.gametime.md#infixedstep)), what went down and up, and how far the mouse moved and the wheel turned, are since the step before began rather than this frame: a frame takes no step or several, so a step would otherwise miss a press made in a frame that took none, and two steps in one frame would both take it.

### ReadWindowInput

```csharp
public InputState ReadWindowInput()
```

[`World.ReadInput`](abyss.core.world.md#readinput), of the primary window's keyboard and mouse whoever they are for: what an editor drawing its own interface reads, its cursor in the window.

### ReadText

```csharp
public ReadOnlySpan<uint> ReadText()
```

Everything typed for the game since the last call: Unicode scalar values in the order they were typed.

**Returns** The characters, over memory the engine owns, valid until the next call or until the world is disposed: copy what you keep.

Each character is reported once: the engine keeps a position, so a skipped frame's characters come with the next call. Enter, Tab and Backspace are not here but in [`World.ReadInput`](abyss.core.world.md#readinput), where a text field handles them, so a confirmed name never gets a newline. A game the editor plays is typed nothing while the Game view does not have the keyboard, as [`World.ReadInput`](abyss.core.world.md#readinput); what was typed then is not kept for it.

### ReadWindowText

```csharp
public ReadOnlySpan<uint> ReadWindowText()
```

[`World.ReadText`](abyss.core.world.md#readtext), of everything typed into the primary window whoever it is for: what an editor's own fields are typed into, read apart from the game's, so each has every character once.

**Returns** The characters, over memory the engine owns, valid until the next call or until the world is disposed.

### ReadKeys

```csharp
public ReadOnlySpan<KeyEvent> ReadKeys()
```

Every key that went down or came up for the game since the last call, in order: what [`World.ReadInput`](abyss.core.world.md#readinput)'s snapshot cannot say, as Ctrl+A then Shift+X in one frame reads there like Ctrl+Shift+A. Each once; repeats and keys the engine does not name are left out, and in a game the editor plays, those while the Game view does not have the keyboard.

**Returns** The events, over memory the engine owns, valid until the next call or until the world is disposed.

### ReadWindowKeys

```csharp
public ReadOnlySpan<KeyEvent> ReadWindowKeys()
```

[`World.ReadKeys`](abyss.core.world.md#readkeys), of every key in the primary window whoever it is for: what an editor's shortcuts read, apart from the game's.

**Returns** The events, over memory the engine owns, valid until the next call or until the world is disposed.

### ReadFileDrops

```csharp
public IReadOnlyList<FileDrop> ReadFileDrops()
```

Every file dragged over one of the world's windows, or dropped on one, since the last call, in the platform's order: each file [`FileDropKind.Hovered`](abyss.core.filedropkind.md), then [`FileDropKind.Dropped`](abyss.core.filedropkind.md) or one [`FileDropKind.Canceled`](abyss.core.filedropkind.md). The platform does not say where a file was let go of (`abyss_core::input::FileDropStream`). Empty with no window.

### Entities

```csharp
public int Entities(int skip, Span<EntityRow> into, out int total)
```

Fills `into` with a page of this world's entities, in id order, the engine's own included. Walks and sorts every entity: not for every frame on a large world.

**Parameters**

- `skip`: How many entities to pass over before filling the buffer.
- `into`: Where the page goes. May be empty to ask only for the total.
- `total`: How many entities the world holds altogether.

**Returns** How many were written.

### ComponentsOf

```csharp
public ComponentId[] ComponentsOf(ulong entity)
```

The components an entity carries, in a stable order.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone or never existed.

### ArchetypeComponents

```csharp
public ComponentId[] ArchetypeComponents(uint archetype)
```

The components every entity in one archetype carries, in [`World.ComponentsOf`](abyss.core.world.md#componentsof)'s order: what a list asks instead of [`World.ComponentsOf`](abyss.core.world.md#componentsof) for each entity. Kept for the world's life, as Bevy never changes what an archetype holds.

**Parameters**

- `archetype`: A number from [`EntityRow.Archetype`](abyss.core.entityrow.md#archetype).

**Exceptions**

- `AbyssException`: The number names no archetype this world has built.

### Requires

```csharp
public ComponentId[] Requires(ComponentId component)
```

What Bevy puts on an entity along with a component: the components it requires, and theirs (a `Transform` brings `GlobalTransform`). The type's answer, the same for every entity.

**Parameters**

- `component`

**Exceptions**

- `AbyssException`: The id names nothing.

### Given

```csharp
public ComponentGiven[] Given(ulong entity, ReadOnlySpan<ComponentId> roots, ReadOnlySpan<ComponentId> asked)
```

What a load would give each of `asked` on its own, field by field, if the entity were built from `roots` as a load builds it: what a scene does not need to write.

**Parameters**

- `entity`: The entity whose values are compared.
- `roots`: What a load adds to it, in order.
- `asked`: The components to answer for: any component, a root or one a root might bring.

**Returns** One answer per entry of `asked`, in order.

**Exceptions**

- `AbyssException`: The entity is gone, or an id names nothing.

Bevy is asked rather than the types' defaults, since a requirement can supply its own value: an empty entity is given the roots, with their hooks run as for a load, compared field by field and enum by enum, and despawned again. For an enum that differs, the result is its variant with only the fields the load does not give ([`ComponentGiven.Differences`](abyss.core.componentgiven.md#differences)). Structural: chunks resolved before it are stale.

### StartOf

```csharp
public byte[] StartOf(ComponentId component)
```

What a new value of a component made from bytes starts as, which a scene load and [`World.AddComponent`](abyss.core.world.md#addcomponent) give it: the engine's default for its own (a transform's identity), the field initializers for one declared from C\#, else zero.

**Parameters**

- `component`: A component whose values are made from bytes, see [`ComponentTraits.PlainData`](abyss.core.componenttraits.md); or a list, whose start is a new item's.

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentNotPlainData` for one that is not, whose own type makes it.

### SerializesAllFields

```csharp
public bool SerializesAllFields(ComponentId component)
```

Whether a scene writes every field of a component, even one a load would give the same value: it is marked [`SerializeAllFieldsAttribute`](abyss.core.serializeallfieldsattribute.md), or its Rust type `#[reflect(SerializeAllFields)]`.

**Parameters**

- `component`: Which component.

### EntityName

```csharp
public string? EntityName(ulong entity)
```

What an entity is called (Bevy's `Name`), or `null` if nothing named it. See [`World.SetEntityName`](abyss.core.world.md#setentityname).

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The world does not hold that entity.

### SetEntityName

```csharp
public bool SetEntityName(ulong entity, string? name)
```

Gives an entity a name, or takes it away for null. The engine owns the name, a string that cannot cross as bytes. Moves the entity between archetypes, so outstanding chunks are stale.

**Parameters**

- `entity`: The entity to name.
- `name`: What to call it, or null to remove the name.

**Returns** Whether the entity was there to name.

### ComponentByName

```csharp
public ComponentId? ComponentByName(string name)
```

Finds the component registered under a name, as a file names it, or `null`: the engine's first, so a game's own `Transform` does not take the name over, then those declared from C\#, then every one Bevy's type registry knows, by its short name or its full Rust path where two share one.

**Parameters**

- `name`

### ComponentsFormerlyNamed

```csharp
public IReadOnlyList<ComponentId> ComponentsFormerlyNamed(string name)
```

Every component that says it was called `name` before, for a scene naming a component as it was: [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md) on a C\# struct, `#[reflect(@FormerlySerializedAs("..."))]` on a Rust type. What an editor said ([`World.SayRenamed`](abyss.core.world.md#sayrenamed)) first, then C\#'s, then the engine's; more than one is the caller's to refuse. Only what the code declares now: a type let go of ([`World.ForgetTypesFrom`](abyss.core.world.md#forgettypesfrom)) says nothing.

**Parameters**

- `name`: The name a file holds.

### SayRenamed

```csharp
public void SayRenamed(string was, string now)
```

Takes the components called `was` and `now` as one, as though its struct said `[FormerlySerializedAs(was)]`: for an editor that renamed a component in a game's code and files. Both ways, as the code is renamed before it is built again, and for the life of the world, so each earlier name finds it.

**Parameters**

- `was`: What the component was called.
- `now`: What it is called now.

### ParentOf

```csharp
public ulong? ParentOf(ulong entity)
```

Which entity this one is a child of, or `null` if it is a root. Bevy's `ChildOf` is read, never written: a parent is changed with [`CommandBuffer.SetParent`](abyss.core.commandbuffer.md#setparent).

**Parameters**

- `entity`

### Place

```csharp
public Placement Place(ulong entity, ulong parent, ulong before, bool keepWorld)
```

Moves an entity in the hierarchy, as dragging it does: under `parent`, or to the top level for zero, before `before`, or last for zero.

**Parameters**

- `entity`: The entity to move.
- `parent`: The new parent, or zero for the top level.
- `before`: The sibling it goes before there, or zero for last.
- `keepWorld`: Whether it keeps its world position, rotation and scale; otherwise it keeps its local transform.

**Returns** Where it was, which is what moves it back.

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidPlacement` for a place it cannot go (under itself or a descendant, before itself or a non-sibling, or among the engine's own entities), and `AbyssStatus.EntityNotFound` for a missing entity. Nothing moves then.

### ReadTransform

```csharp
public Transform? ReadTransform(ulong entity)
```

An entity's transform, or null for one with none.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is not there.

### WriteTransform

```csharp
public void WriteTransform(ulong entity, Transform transform)
```

Writes a whole transform onto an entity, one field at a time, as the engine lets a transform be written: see [`WriteComponent`](abyss.core.world.md#writecomponent). What puts an entity's transform back as it was, after a [`World.Place`](abyss.core.world.md#place) that did not keep it.

**Parameters**

- `entity`
- `transform`

**Exceptions**

- `AbyssException`: The entity is not there, or has no transform.

### OrderRoots

```csharp
public void OrderRoots(ReadOnlySpan<ulong> entities)
```

Puts `entities`, each with no parent, after every other entity with no parent, in the order given: what a load does with a scene's, in the order its file lists them.

**Parameters**

- `entities`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidPlacement` for one with a parent, or the engine's own, and `AbyssStatus.EntityNotFound` for one that is not there. Nothing is ordered then.

### SortAsHierarchy

```csharp
public void SortAsHierarchy(Span<ulong> entities)
```

Sorts `entities` into the order a hierarchy lists them: depth first, each entity's children after it in their order, from the entities with no parent in theirs.

**Parameters**

- `entities`

### NameOf

```csharp
public string NameOf(ComponentId component)
```

What a component is called: the shortest name that finds it again, `Transform`, and the full Rust path only where the short one finds something else, as a scene writes it. Empty when the id names nothing.

**Parameters**

- `component`

### SizeOf

```csharp
public int? SizeOf(ComponentId component)
```

How big one value of a component is, or `null` if the id names nothing.

**Parameters**

- `component`

### LayoutOf

```csharp
public ComponentLayout? LayoutOf(ComponentId component)
```

Where a component's fields sit, found by id, or `null`: the ordinary answer for most of what Bevy declares, which an inspector shows as a component it cannot read. See [`World.LayoutOf`](abyss.core.world.md#layoutof-3).

**Parameters**

- `component`

### ReadComponent

```csharp
public int ReadComponent(ulong entity, ComponentId component, Span<byte> into)
```

Copies one entity's component into `into`, in one crossing, as bytes.

**Parameters**

- `entity`
- `component`
- `into`

**Returns** How many bytes were written.

**Exceptions**

- `AbyssException`: The entity is gone, does not carry the component, or the buffer is too small.

### WriteComponent

```csharp
public void WriteComponent(ulong entity, ComponentId component, int offset, ReadOnlySpan<byte> bytes)
```

Writes bytes into one entity's component at `offset`.

**Parameters**

- `entity`
- `component`
- `offset`
- `bytes`

Refused (`AbyssStatus.ComponentNotWritable`) unless the component is plain data ([`World.RegisterComponent`](abyss.core.world.md#registercomponentt)) or the write lies inside a field the engine described, where every bit pattern is valid: never over an `Entity` or a `Handle`. Published through Bevy's change detection, as a system's write is.

### IsEngineComponent

```csharp
public bool IsEngineComponent(ComponentId component)
```

Whether the component is one the engine declares itself, which [`World.EngineComponent`](abyss.core.world.md#enginecomponentt) binds a mirror to; whether writes to it are published is [`World.TraitsOf`](abyss.core.world.md#traitsof)'s answer.

**Parameters**

- `component`

### TraitsOf

```csharp
public ComponentTraits TraitsOf(ComponentId component)
```

What a component is, in one crossing; [`ComponentTraits.None`](abyss.core.componenttraits.md) if the id names nothing.

**Parameters**

- `component`

### AddComponent

```csharp
public bool AddComponent(ulong entity, ComponentId component)
```

Puts a component on an entity with a starting value, as Add Component does: a Rust type's default, with what it requires (a light brings its transform), or zeroes for one declared from C\#. How a Bevy or plugin component gets onto an entity from C\#, as a spawn's bytes cannot hold a handle, an enum or a string. False where the entity has it already, which is left as it is. Structural.

**Parameters**

- `entity`
- `component`

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentHasNoDefault` for a Rust type without `#[reflect(Component, Default)]`, or the entity is gone.

### RemoveComponent

```csharp
public bool RemoveComponent(ulong entity, ComponentId component)
```

Takes a component off an entity, and reports whether it was there to take. What it required stays, as something else may need it: taking `Transform` leaves `GlobalTransform`. Structural when it removed something.

**Parameters**

- `entity`
- `component`

**Exceptions**

- `AbyssException`: The entity is gone, or the id names a resource or nothing.

### AddableComponents

```csharp
public IReadOnlyList<AddableComponent> AddableComponents()
```

Every component Add Component offers, by the name that finds it again: those of Bevy and every plugin that Bevy's registry can make, and every one declared from C\#, listed as `game`'s. Not what Bevy works out for itself. Sorted by name.

### About

```csharp
public EngineAbout About()
```

What the editor's Help \> About says of the engine this world runs: the Bevy it is built on, and the graphics adapter its renderer chose and the API it draws through, none for a world that draws nothing.

### ChoicesOf

```csharp
public IReadOnlyList<ComponentChoice> ChoicesOf(ComponentId component)
```

The enums a component holds, which its layout cannot describe; empty for one declared from C\#, or one Bevy's registry cannot reach. Never changes while the world lives. See [`ComponentChoice`](abyss.core.componentchoice.md).

**Parameters**

- `component`: Which component.

**Exceptions**

- `AbyssException`: The id names no component.

### ComputedFieldsOf

```csharp
public IReadOnlyList<string> ComputedFieldsOf(ComponentId component)
```

The paths of the fields inside a component Bevy works out for itself, each covering what is under it (a camera's `computed`); one inside an enum named by the enum's path, the variant and the field, `Perspective.aspect_ratio`. A scene leaves them out and the inspector does not let them be edited, as [`ComponentTraits.Computed`](abyss.core.componenttraits.md) for a whole component. Kept: it never changes.

**Parameters**

- `component`: Which component.

**Exceptions**

- `AbyssException`: The id names no component.

### IsComputedField

```csharp
public bool IsComputedField(ComponentId component, string path)
```

Whether a field of a component - a path its layout or its enums name, or one inside an enum's variant - is one Bevy works out for itself; see [`World.ComputedFieldsOf`](abyss.core.world.md#computedfieldsof).

**Parameters**

- `component`: Which component.
- `path`: The field's path, dotted through any nesting.

### ChoicesIn

```csharp
public IReadOnlyDictionary<string, string> ChoicesIn(ulong entity, ComponentId component)
```

The value of every enum an entity's component holds, by path, as JSON as Bevy's reflection writes it; one holding an asset handle is left out.

**Parameters**

- `entity`: The entity.
- `component`: Which of its components.

**Exceptions**

- `AbyssException`: The entity is gone (`AbyssStatus.EntityNotFound`) or does not carry the component.

### SetChoice

```csharp
public void SetChoice(ulong entity, ComponentId component, string path, string value)
```

Sets the enum at `path` in an entity's component to a JSON value in Bevy's reflection format, marking it changed as any write through Bevy does. Fields may be left out, as a scene writes them: they keep the variant's current values, or start as choosing the variant starts them ([`ChoiceVariant.Value`](abyss.core.choicevariant.md#value)).

**Parameters**

- `entity`: The entity.
- `component`: Which of its components.
- `path`: Where the enum is, as in [`ComponentChoice.Path`](abyss.core.componentchoice.md#path).
- `value`: The value, as JSON.

**Exceptions**

- `AbyssException`: `AbyssStatus.ChoiceNotFound` for a path that names no enum, `AbyssStatus.InvalidChoice` for a value that is not one of its variants, or an entity error.

### TakeComponents

```csharp
public int TakeComponents(ulong entity, ReadOnlySpan<ComponentId> components, ulong token)
```

Takes components off an entity and keeps each whole, an asset handle's included, under `token` for [`World.PutBackComponents`](abyss.core.world.md#putbackcomponents): what an undo of Remove Component needs. Components it lacks are passed over; the same token again replaces what was kept. Structural.

**Parameters**

- `entity`
- `components`
- `token`

**Returns** How many it took.

**Exceptions**

- `AbyssException`: The entity is gone.

### PutBackComponents

```csharp
public int PutBackComponents(ulong entity, ulong token)
```

Puts back on an entity what [`TakeComponents`](abyss.core.world.md#takecomponents) kept under `token`, as it was - and keeps it, so an undo can be redone and undone again.

**Parameters**

- `entity`
- `token`

**Returns** How many it put back: none for a token nothing is kept under.

**Exceptions**

- `AbyssException`: The entity is gone.

### ResetComponents

```csharp
public int ResetComponents(ulong entity, ReadOnlySpan<ComponentId> components, ulong token)
```

Sets components of an entity back to what [`World.AddComponent`](abyss.core.world.md#addcomponent) starts them as, each value replaced where it is, and keeps what each held whole, an asset handle's included, under `token` for [`World.UndoReset`](abyss.core.world.md#undoreset): what the Inspector's Reset does. A Rust type's value is replaced by an insert, which runs its hooks; a list is emptied. Components it lacks are passed over; the same token again replaces what was kept. Structural.

**Parameters**

- `entity`
- `components`
- `token`

**Returns** How many it reset.

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentHasNoDefault` for a component nothing says how to start, before any is reset, or the entity is gone.

### UndoReset

```csharp
public int UndoReset(ulong entity, ulong token)
```

Puts what [`ResetComponents`](abyss.core.world.md#resetcomponents) kept under `token` back over an entity's components, each as it was - and keeps it, so a reset can be redone and undone again.

**Parameters**

- `entity`
- `token`

**Returns** How many it put back: none for a token nothing is kept under.

**Exceptions**

- `AbyssException`: The entity is gone.

### TakeEntities

```csharp
public TakenEntities TakeEntities(ulong entity, ulong token)
```

Takes an entity and everything under it out of the world, each value kept whole under `token` for [`World.PutBackEntities`](abyss.core.world.md#putbackentities): what the hierarchy's Delete does. The same token again replaces what was kept. Structural.

**Parameters**

- `entity`
- `token`

**Returns** Where it was, and how many entities went.

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidPlacement` for the engine's own, which nobody takes out of the world, and `AbyssStatus.EntityNotFound` for an entity that is not there. Nothing is taken then.

### KeepEntities

```csharp
public TakenEntities KeepEntities(ulong entity, ulong token)
```

Keeps an entity and everything under it under `token`, as [`World.TakeEntities`](abyss.core.world.md#takeentities) does, and leaves them in the world: what [`World.PutBackEntities`](abyss.core.world.md#putbackentities) spawns then is a copy, what Duplicate makes, an entity inside a value pointing at its copy. Not structural.

**Parameters**

- `entity`
- `token`

**Returns** Where it is, and how many entities were kept.

**Exceptions**

- `AbyssException`: As [`World.TakeEntities`](abyss.core.world.md#takeentities); nothing is kept then.

### ForgetEntities

```csharp
public bool ForgetEntities(ulong token)
```

Lets go of what [`World.TakeEntities`](abyss.core.world.md#takeentities) or [`World.KeepEntities`](abyss.core.world.md#keepentities) kept under `token`, and of the assets its values held with it.

**Parameters**

- `token`

**Returns** Whether anything was kept under it.

### PutBackEntities

```csharp
public IReadOnlyList<(ulong Was, ulong Is)> PutBackEntities(ulong token)
```

Puts back what [`World.TakeEntities`](abyss.core.world.md#takeentities) kept under `token`, each as a new entity, and keeps it, so it can be put back again.

**Parameters**

- `token`

**Returns** Each as its old id and its new one, the one taken first first; none for a token nothing is kept under.

Bevy gives an id out once, so each comes back as another entity; an entity inside a value that went with it, an [`EntityRef`](abyss.core.entityref.md) included, is the one it is now. What names one from outside still names what it did, which [`Repoint`](abyss.core.world.md#repoint) moves to them. The one taken first has no parent until [`World.Place`](abyss.core.world.md#place) gives it one. Structural.

### ReportTaken

```csharp
public TakenReport ReportTaken(ulong token)
```

What [`World.TakeEntities`](abyss.core.world.md#takeentities) keeps under `token`; nothing for a token nothing is kept under.

**Parameters**

- `token`

### UseLayers

```csharp
public void UseLayers(LayerSettings settings)
```

The project's layers by name: what [`World.Layers`](abyss.core.world.md#layers) says from now on. What the editor tells the world as Project Settings changes them, and a game as it starts.

**Parameters**

- `settings`

### LayerOf

```csharp
public int LayerOf(ulong entity)
```

The layer an entity is on: Default, 0, for one that says none.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The entity is gone.

### SetLayer

```csharp
public bool SetLayer(ulong entity, int layer)
```

Puts an entity on layer `layer`, of the project's 32: what it is drawn on, as a camera's culling mask draws it. Default, 0, is where an entity is until it says otherwise, and one put back on it says nothing again, so a scene does not keep it.

**Parameters**

- `entity`
- `layer`

**Returns** Whether that changed anything: false when it was on it already.

**Exceptions**

- `ArgumentOutOfRangeException`: The number is not one of the 32.
- `AbyssException`: The entity is gone.

### CullingMaskOf

```csharp
public LayerMask CullingMaskOf(ulong camera)
```

The layers a camera draws: every one unless it says otherwise.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: The entity is gone.

### SetCullingMask

```csharp
public bool SetCullingMask(ulong camera, LayerMask mask)
```

Has a camera draw the layers of `mask`, and no other.

**Parameters**

- `camera`
- `mask`

**Returns** Whether that changed anything.

**Exceptions**

- `AbyssException`: The entity is gone.

### SetLight

```csharp
public void SetLight(ulong light, Vector3 color, float intensity)
```

Gives a light of the game's - a scene's directional, point or spot light - the `color` (sRGB) and `intensity` asked. Writes nothing where it is so already, so it may be asked every frame: a sun going down, say.

**Parameters**

- `light`
- `color`
- `intensity`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no light, an intensity less than nothing, or a number that is not one.

### LightOf

```csharp
public SceneLight LightOf(ulong light)
```

A light's kind, color and strength.

**Parameters**

- `light`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no light.

### SetAmbientLight

```csharp
public void SetAmbientLight(ulong camera, AmbientLighting? ambient)
```

Lights what a camera of the game's sees by `ambient`, or by the world's ambient light again for null. Writes nothing where it is so already, so it may be asked every frame: a night darkening, say.

**Parameters**

- `camera`
- `ambient`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no camera, a brightness less than nothing, or a number that is not one.

### AmbientLightOf

```csharp
public AmbientLighting? AmbientLightOf(ulong camera)
```

The ambient light a camera of the game's sees by as its own; null where it sees by the world's.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no camera.

### LinePointsOf

```csharp
public static List<Vector3>? LinePointsOf(ReadOnlySpan<byte> json)
```

A Line's points as their JSON's UTF-8 says them, each `[x, y, z]`; null for anything else.

**Parameters**

- `json`

### LinePointsWritten

```csharp
public static string LinePointsWritten(IEnumerable<Vector3> points)
```

A Line's points written as the engine reads its `points` choice: `[[x, y, z], ...]`.

**Parameters**

- `points`

### RegisterList\<T\>

```csharp
public ListType<T> RegisterList<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string? name, in T start) where T : unmanaged
```

Registers a list component whose items are `T`, with where its fields are and how to show them, as [`RegisterComponent<T>`](abyss.core.world.md#registercomponentt-3) registers a component; `start` is what a new item starts as. The generator behind [`AbyssListAttribute`](abyss.core.abysslistattribute.md) calls this.

**Type parameters**

- `T`: The plain-data struct one item is.

**Parameters**

- `fields`: Where an item's fields are.
- `hints`: How to show them.
- `name`: The name the engine knows it by; defaults to the type's.
- `start`: A new item, as it starts.

**Exceptions**

- `ArgumentException`: A hint does not fit the fields.
- `AbyssException`: The fields do not fit an item, or the item has no size.

### List\<T\>

```csharp
public ListType<T> List<T>() where T : unmanaged
```

The list component `T` is the item of, as it was registered here.

**Type parameters**

- `T`

**Exceptions**

- `InvalidOperationException`: Nothing has registered it in this world.

### IsList

```csharp
public bool IsList(ComponentId component)
```

Whether a component is a list.

**Parameters**

- `component`

### ListOf\<T\>

```csharp
public DynamicList<T> ListOf<T>(ulong entity) where T : unmanaged
```

An entity's list of `T`, to read and write in place, and marked changed. Valid until the world's next structural change; see [`DynamicList<T>`](abyss.core.dynamiclist-1.md).

**Type parameters**

- `T`

**Parameters**

- `entity`

**Exceptions**

- `InvalidOperationException`: Nothing has registered `T` as a list's item.
- `AbyssException`: The entity is gone, or carries no such list.

### ListLayoutOf

```csharp
public ListLayout? ListLayoutOf(ComponentId component)
```

What one item of a list component is; null for one that is no list.

**Parameters**

- `component`

### ListCount

```csharp
public int ListCount(ulong entity, ComponentId list)
```

How many items an entity's list holds.

**Parameters**

- `entity`
- `list`

**Exceptions**

- `AbyssException`: The entity is gone, or the component is no list it carries.

### ReadList

```csharp
public byte[] ReadList(ulong entity, ComponentId list)
```

A copy of an entity's list's items, as bytes: [`ListLayout.ItemSize`](abyss.core.listlayout.md#itemsize) of them to an item.

**Parameters**

- `entity`
- `list`

**Exceptions**

- `AbyssException`: The entity is gone, or the component is no list it carries.

### WriteList

```csharp
public void WriteList(ulong entity, ComponentId list, int offset, ReadOnlySpan<byte> bytes)
```

Writes `bytes` into an entity's list's items, `offset` bytes in, and marks it changed.

**Parameters**

- `entity`
- `list`
- `offset`
- `bytes`

**Exceptions**

- `AbyssException`: The write reaches past the items the list holds, the entity is gone, or the component is no list it carries.

### SetList

```csharp
public void SetList(ulong entity, ComponentId list, ReadOnlySpan<byte> bytes)
```

Gives an entity's list `bytes` as its items, in place of what it held.

**Parameters**

- `entity`
- `list`
- `bytes`

**Exceptions**

- `AbyssException`: The bytes are not whole items, the entity is gone, or the component is no list it carries.

### SetList\<T\>

```csharp
public void SetList<T>(ulong entity, ListType<T> list, ReadOnlySpan<T> items) where T : unmanaged
```

Gives an entity's list `items`, in place of what it held.

**Type parameters**

- `T`

**Parameters**

- `entity`
- `list`
- `items`

**Exceptions**

- `AbyssException`: The entity is gone, or carries no such list.

### ResizeList

```csharp
public void ResizeList(ulong entity, ComponentId list, int count)
```

Makes an entity's list hold `count` items: those past it let go of, and each new one a copy of the last it held, or a new item as its declaration starts one where it held none. What the Inspector's size does.

**Parameters**

- `entity`
- `list`
- `count`

**Exceptions**

- `AbyssException`: The entity is gone, or the component is no list it carries.

### UseLocalized

```csharp
public void UseLocalized(IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)> assets)
```

Uses the project's localized assets, each by its path and identity: what the editor does, and a game played from its folders; a built game reads its packs'. Each is shown in the file its language is, at once; one no longer given shows its default.

**Parameters**

- `assets`

### LocalizedFileOf

```csharp
public string? LocalizedFileOf(string path)
```

The file the localized asset at `path` shows now; null where none is known by it.

**Parameters**

- `path`

### ReloadMaterial

```csharp
public MaterialId? ReloadMaterial(string path)
```

Rereads a material file that has been loaded and returns its current material; null for a file not loaded, which is read when something asks for it.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: The file cannot be read, or holds something invalid.

The editor calls this when a material file is saved. The material changes in place, so everything drawn with it shows the file's new contents, and values the file no longer has return to its shader's defaults. An unreadable file leaves the material as it was.

A file that switches between Bevy's own surface and a game's shader becomes a new material, since those are different material types and an id has one type: everything drawn with the old one switches to the new one, which takes the path, and the world releases the old one, which goes once nothing else holds it. Switching from one shader to another keeps the id.

### MaterialFileText

```csharp
public string MaterialFileText(MaterialId material)
```

A material as a material file says it, to be written to one.

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: No material has that id, or a model's has not arrived yet; [`World.StateOf`](abyss.core.world.md#stateof-4) says when it has.

Its shader, every value it holds now, and the images its slots hold by their paths. For one read out of a material file, what that file said that the shader does not take is kept; for any other - a model's, or one made in code - it is what a new file for it would say. An image made from pixels has no path, and its slot is written empty.

### UseAssetIndex

```csharp
public void UseAssetIndex(AssetDatabase assets, AssetDatabase? shaders = null)
```

Tells the engine every file's identity and where it is now, and of what an importer made that has one of its own ([`AssetDatabase.Parts`](abyss.core.assetdatabase.md#parts)), replacing what it was told before: what a material file's references by identity are found through.

**Parameters**

- `assets`: The asset root's files.
- `shaders`: The game's shaders folder's files, or null for none.

**Exceptions**

- `AbyssException`: The world has been disposed of.

Told again whenever either database is read again, so a file moved or renamed is found where it is now. A game's shaders are named as a material file names them, under `shaders/`.

### UseAssetIndex

```csharp
public void UseAssetIndex(IEnumerable<(string Path, AssetGuid Id)> assets, IEnumerable<(string Path, AssetGuid Id)>? shaders = null)
```

Tells the engine every file's identity and where it is now, from lists of them: what the editor hands the world's thread, read while its databases may be read again on its own.

**Parameters**

- `assets`: The asset root's files, by their paths under it.
- `shaders`: The game's shaders folder's files, by their paths in it, a package's after its id, or null for none.

**Exceptions**

- `AbyssException`: The world has been disposed of.

### MoveAssetPaths

```csharp
public int MoveAssetPaths(string from, string to, bool shaders = false)
```

Updates the paths of what the world loaded from a renamed or moved file or folder, each asset keeping its id: an entity drawn with a renamed material reports the new name, a scene saves it there, and editing the material writes to the file where it now is instead of recreating the old path.

**Parameters**

- `from`: The old path under the asset root: `materials/rock.mat`.
- `to`: The new path.
- `shaders`: Whether these are the game's shaders, named within their own folder: `water.wesl`.

**Returns** How many of the world's assets moved.

**Exceptions**

- `AbyssException`: The world has been disposed.

A folder moves everything in it, and a model its parts (`models/a.gltf#Mesh0`). The editor calls it for each file it renames or moves; a game that moves its own files should call it too.

### MissingMaterial

```csharp
public MaterialId MissingMaterial(string path, AssetGuid id = default)
```

The material standing for the material file at `path`, which is not there: drawn magenta and unlit, so what is drawn with it is seen to miss its material rather than not drawn at all. It keeps the file's path, and `id` where one is given, so a scene saved meanwhile names the file as it did, and the file put back is read into it. One for each path; its state is [`AssetState.Missing`](abyss.core.assetstate.md).

**Parameters**

- `path`: The material file, under the asset root: `materials/rock.mat`.
- `id`: The identity the file had, as a scene names it, or none.

**Exceptions**

- `AbyssException`: The path is no material file's, or the world has been disposed of.

### MarkMaterialsMissing

```csharp
public int MarkMaterialsMissing(string path, AssetGuid id = default)
```

Has what was read from the material file at `path`, or every one in a folder there, drawn as missing, the file deleted: each entity drawn with it is drawn with [`World.MissingMaterial`](abyss.core.world.md#missingmaterial) of its path, until the file is back.

**Parameters**

- `path`: The file or folder deleted, under the asset root.
- `id`: The identity the file had, or none.

**Returns** How many materials are missing now.

**Exceptions**

- `AbyssException`: The world has been disposed of.

### Tween\<T\>

```csharp
public TweenId Tween<T>(MaterialId material, ShaderParameter<T> value, T to, float seconds, Ease ease = OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null) where T : unmanaged
```

Starts a tween of a material's value: from what it holds once `delay` is over, or from `from`, to `to`, over `seconds`, by `ease`.

**Type parameters**

- `T`

**Parameters**

- `material`: The material whose value it moves.
- `value`: The value, by its key.
- `to`: Where it goes.
- `seconds`: How long one way takes; 0 goes there at once.
- `ease`: How it eases.
- `delay`: How long it waits before it starts, in seconds.
- `loops`: How many times it goes, each way of a ping-pong one; [`Loops.Forever`](abyss.core.loops.md#forever) on and on.
- `pingPong`: Whether every other time it goes back, from where it went to where it came from.
- `unscaled`: Whether it moves by the real clock, on while the game is paused or slowed.
- `from`: Where it starts; null for what the material holds once its delay is over.

**Exceptions**

- `ArgumentOutOfRangeException`: The seconds or the delay are less than 0 or not numbers, or the loops less than 0.
- `NotSupportedException`: The value is a matrix, which a tween does not move.
- `AbyssException`: The material is gone, or has no such value: a key of another shader's.

The material itself changes, for everything drawn with it: to tween one entity's alone, give it a copy first with [`World.CopyMaterial`](abyss.core.world.md#copymaterial). A value of a game's shader is named by the key the build writes for it, `Shaders.Glow.Speed`; one of Bevy's own surface by `Shaders.Standard`'s. A whole number moves through the numbers between and is rounded.

A new tween of the same value of the same material takes the place of the one running; the same tween asked for again goes on as it was. Played in the editor, Stop puts the material back as it was: see [`SnapshotForPlay`](abyss.core.world.md#snapshotforplay). From a system, [`CommandBuffer.Tween`](abyss.core.commandbuffer.md#tweent).

```csharp
world.Tween(glow, Shaders.Glow.Speed, to: 6f, seconds: 0.5f);
world.Tween(coin, Shaders.Standard.Color, to: new Vector4(1, 0.8f, 0, 0), seconds: 0.3f);
```

### StopTweens

```csharp
public int StopTweens(MaterialId material)
```

Stops every tween of a material's values where each is; how many there were.

**Parameters**

- `material`: The material.

### UseImportedModel

```csharp
public void UseImportedModel(string path, string artifact)
```

Says the model at `path` has been imported into `artifact`: every mesh of it is read out of the import, on the engine's IO threads, and each already asked for is too, in place, under the id it has; and its materials are what the import says, at the next tick. A model is never read from its source, so one asked for before its import is told of draws nothing until then.

**Parameters**

- `path`: The model, by its path under the asset root: the file, with no mesh named in it.
- `artifact`: The import, its whole path.

**Exceptions**

- `AbyssException`: The path names a mesh rather than a file, or the import's tables cannot be read; the path goes on waiting for one that can be.

### SetMoon

```csharp
public void SetMoon(ulong light, LightMoon? moon)
```

Makes a directional light of the game's - a scene's directional light - the moon `moon` says, or no moon for null. Writes nothing where it is so already, so it may be asked every frame: a moon swelling as it rises, say.

**Parameters**

- `light`
- `moon`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no directional light, a light that is a sun, a disk not wider than nothing or wider than 90 degrees, a brightness less than nothing, or a number that is not one.

### MoonOf

```csharp
public LightMoon? MoonOf(ulong light)
```

The moon a directional light of the game's is; null where it is none.

**Parameters**

- `light`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no directional light.

### NoteInEditor

```csharp
public string NoteInEditor(ulong entity, ComponentId component)
```

What the plugins have the Inspector say under `component` on `entity` ([`Schedule.NoteInEditor`](abyss.core.schedule.md#noteineditort)), each a line; empty for nothing. What the editor asks as it reads an entity. Engine thread.

**Parameters**

- `entity`
- `component`

### PutPackage

```csharp
public void PutPackage(string id, string folder)
```

Says the package `id` is `folder`, which holds its own `assets` and `shaders`, so a path in it - `acme.physics://models/rock.glb` - is read from there from now on, in place of any folder it was.

**Parameters**

- `id`
- `folder`

**Exceptions**

- `AbyssException`: The id is not a package's; see [`PackagePath.IsId`](abyss.core.packagepath.md#isid).

### TakeOutPackage

```csharp
public bool TakeOutPackage(string id)
```

Takes the package `id` out, so nothing more is read from it, and says whether there was one; what was read from it already stays.

**Parameters**

- `id`

### AssetFileOf

```csharp
public string? AssetFileOf(string path)
```

The file on disk an asset path names: under [`World.AssetRoot`](abyss.core.world.md#assetroot), or under its package's `assets`; null for a world with no asset root, or a path in a package it has not.

**Parameters**

- `path`

### ShaderFileOf

```csharp
public string? ShaderFileOf(string path)
```

The file on disk a shader's path names: under the `shaders` folder beside [`World.AssetRoot`](abyss.core.world.md#assetroot), or under its package's `shaders`; null as for [`World.AssetFileOf`](abyss.core.world.md#assetfileof).

**Parameters**

- `path`

### MountPack

```csharp
public int MountPack(string path)
```

Mounts the pack at `path` over any mounted already, so every load looks in it before the world's folder - an image, a model's meshes, a material, a shader, and a scene the [`SceneLoader`](abyss.core.scenes.sceneloader.md) loads - and says how many entries it holds.

**Parameters**

- `path`

**Exceptions**

- `AbyssException`: The file is not a pack this build reads.

What a built game does as it starts, with [`Pack.Main`](abyss.core.pack.md#main) beside its executable. Every identity the pack holds is known as an index says it, and a game's shaders are drawn from their compiled variants, as there is no text in a pack to draw them from.

### UnmountPack

```csharp
public bool UnmountPack(string path)
```

Takes away the pack mounted from `path` - the last mounted, if it was mounted twice - and its catalog with it, and says whether one was: what a game does with a pack it no longer needs, a level it has left.

**Parameters**

- `path`

What was loaded from it stays loaded; what is loaded after is looked for in the packs left, and the folder.

### Packed

```csharp
public (Pack Pack, PackEntryKind Kind)? Packed(string name)
```

What the mounted packs hold under a path, from the last mounted that holds it: the pack, and what it holds.

**Parameters**

- `name`

### PackMaterial

```csharp
public byte[] PackMaterial(string path)
```

The `.abymat` the material file at `path` packs into, every file it names by its identity.

**Parameters**

- `path`

**Exceptions**

- `AbyssException`: The file, or its shader, cannot be read, or names a file the index does not know.

### PackedShaderLayout

```csharp
public byte[] PackedShaderLayout(ShaderId shader)
```

What a pack holds of a game's shader as its part 0: its layout, with what each value starts as.

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: The id names no shader.

### EnablePainting

```csharp
public ulong EnablePainting()
```

Installs the camera painted triangles are drawn by, and the white texture. Safe to call more than once; needs assets but not a renderer, so painting is testable without a window.

**Returns** The camera entity, an ordinary entity.

### SetPaintTexture

```csharp
public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels)
```

Puts an RGBA image where batches naming `id` find it; replacing an id keeps the image, so what was drawn with it needs no rebuilding, as a font atlas remade at another size.

**Parameters**

- `id`: What batches name: any number but `uint.MaxValue`, the engine's.
- `width`: Width in pixels.
- `height`: Height in pixels.
- `pixels`: Exactly `width * height * 4` bytes, red first; anything else is refused.

### SetPaintTexture

```csharp
public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels, bool nearest)
```

[`SetPaintTexture`](abyss.core.world.md#setpainttexture), its pixels drawn as squares however large it is drawn where `nearest` says so, rather than smoothed: an image whose Filter Mode is Point, as the Sprite Editor draws it.

**Parameters**

- `id`
- `width`
- `height`
- `pixels`
- `nearest`

### ShowImageIn

```csharp
public void ShowImageIn(uint id, ImageId image)
```

Has batches naming `id` show `image`, an image of the world's, as it is at each frame: a render texture's picture as its camera draws it. Showing the image it shows already changes nothing, so a caller may say it at every frame.

**Parameters**

- `id`: What batches name: any number but `uint.MaxValue`, the engine's.
- `image`: The image.

**Exceptions**

- `AbyssException`: The id is the engine's, or the image is not one of the world's.

### Paint

```csharp
public uint Paint(ReadOnlySpan<PaintVertex> vertices, ReadOnlySpan<uint> indices, ReadOnlySpan<PaintBatch> batches)
```

Draws one frame of triangles, in one crossing however many controls it has.

**Parameters**

- `vertices`: Every vertex of the frame.
- `indices`: Triangle indices into `vertices`.
- `batches`: The draw commands, in the order they are drawn, which is the whole of the z order.

**Returns** How many triangles reached a mesh, after clipping removed some and cut others: what tells a frame clipped away from one that never arrived.

### PaintDrawCalls

```csharp
public uint PaintDrawCalls()
```

How many draw calls the last painted frame needed: one for an interface with a single texture, one more for each texture added.

### Placements

```csharp
public HandlePlacement[] Placements(ReadOnlySpan<ulong> picked)
```

Each of `picked` that the editor's move, rotate and scale handles can move, in the order given and once each: what it takes to draw a handle where it goes and to move each by what it did. Not the engine's own camera and light, nor an entity with no transform or that is not there. See `abyss_core::handle`.

**Parameters**

- `picked`

### SetTransforms

```csharp
public void SetTransforms(ReadOnlySpan<Placed> moves)
```

Gives each entity its transform, and works out at once where it and what is under it are in the world, as Bevy's propagation will after the frame's own work: so what is drawn over the scene this frame, the outline of what is picked, is where the scene is drawn. All of them or none. See `abyss_core::handle`.

**Parameters**

- `moves`

**Exceptions**

- `AbyssException`: `AbyssStatus.EntityNotFound` for an entity that is not there, `AbyssStatus.ComponentNotPresent` for one with no transform, and `AbyssStatus.InvalidPlacement` for the engine's own or a transform with a number that is not one. Nothing is written then.

### RestartGame

```csharp
public void RestartGame()
```

Makes the next frame the game plays its first again: its startup systems run before it, as they did before its first, and Bevy's clock, which its Rust systems read, starts again from zero. What an editor does at every Play. What always runs is not started again; it has been running all along.

### EndGame

```csharp
public void EndGame()
```

Ends the game the world plays, once its schedules have stopped: every UI document's class told it is hidden and every document taken away, the settings the game shared saved where they changed and let go of, and its network stopped, telling the other side. What runs a game calls it as the game stops: the engine's player as it quits, and an editor at Stop and before it loads the game's code again.

An editor shows each document again as a preview, afresh, in the next frame. The game's classes are let go of with it, so the code they came from can be unloaded.

### StepGame

```csharp
public void StepGame()
```

Lets the game have the whole of the next frame, and holds it again at the start of the one after: what an editor's Step does. [`World.GameMode`](abyss.core.world.md#gamemode) says [`GameMode.Playing`](abyss.core.gamemode.md) for that frame and [`GameMode.Paused`](abyss.core.gamemode.md) from the next.

The whole of a frame from its start, so Bevy's clock moves on by that frame, as it would had the game been playing: held while the game is paused, it cannot be let go of halfway through a frame it has already been read in. Setting [`World.GameMode`](abyss.core.world.md#gamemode) forgets a step not yet taken.

### Snapshot

```csharp
public WorldSnapshot Snapshot(ReadOnlySpan<ulong> except = null)
```

Keeps what every entity holds, to be put back with [`WorldSnapshot.Restore`](abyss.core.worldsnapshot.md#restore).

**Parameters**

- `except`: Entities to leave out, and alone when it is put back: what the caller drives itself, such as an editor's camera. The engine's own entities - windows, observers - are always left alone.

**Exceptions**

- `AbyssException`: An id in `except` is not one.

### SnapshotForPlay

```csharp
public WorldSnapshot SnapshotForPlay(ReadOnlySpan<ulong> except = null)
```

Keeps what every entity holds as [`Snapshot`](abyss.core.world.md#snapshot) does, and every material the world holds besides: what an editor keeps as a game begins to play, so that [`WorldSnapshot.Restore`](abyss.core.worldsnapshot.md#restore) also puts back what the game did to a material - a value set, a tween - stopping its tweens of materials first.

**Parameters**

- `except`

**Exceptions**

- `AbyssException`: An id in `except` is not one.

A material file's is read again from its file, which keeps what the Inspector saved to it as the game played; any other material is put back as it was. Only what changed is put back.

### UseInputActions

```csharp
public void UseInputActions(InputActions actions)
```

Uses `actions` from the next frame - what the editor tells the world as a game plays, and a game as it starts - every player starting again: its maps on as the actions say, nothing held, and its own bindings as the player's folder keeps them, where there is one.

**Parameters**

- `actions`

**Exceptions**

- `AbyssException`: The engine cannot use them, saying why; it keeps the ones it had.

### ChangeInputActions

```csharp
public void ChangeInputActions(InputActions actions)
```

Changes to `actions` from the next frame as the game plays - what the editor tells the world as its Input page changes them - each player keeping the maps it has on, what it holds and its own bindings that still fit, by their identities; a map or action new to them starts as they say.

**Parameters**

- `actions`

**Exceptions**

- `AbyssException`: The engine cannot use them, saying why; it keeps the ones it had.

### SetGameInput

```csharp
public void SetGameInput(GameInput input)
```

Says what of the devices the game has and where its picture is: what the editor says each frame - the keyboard and mouse only while its Game panel has focus - and a game on its own never does, having all of them in its window.

**Parameters**

- `input`

**Exceptions**

- `AbyssException`: The picture's window is none of the engine's.

### ListenForInput

```csharp
public void ListenForInput(bool on, MouseButtons? mouse = null)
```

Starts listening for the next key, gamepad button, stick pushed past halfway or mouse button of `mouse` (any where it says nothing), or stops; see [`World.HeardInput`](abyss.core.world.md#heardinput).

**Parameters**

- `on`
- `mouse`

Heard whatever devices the game has, and only what goes down after it begins: not a key held, nor the click that began it. The editor's Input page hears the middle and side buttons alone, as its left and right clicks stop it listening.

### InputOf

```csharp
public PlayerInput InputOf(int player)
```

A player's input actions, to ask about each frame; see [`PlayerInput`](abyss.core.playerinput.md).

**Parameters**

- `player`: Which player, from zero to below [`World.MaxPlayers`](abyss.core.world.md#maxplayers).

### SimulateKey

```csharp
public void SimulateKey(Key key, bool down)
```

Writes a key going down or up, as a keyboard would: read on the next frame. For a test of a game's input.

**Parameters**

- `key`
- `down`

### SimulateMouseButton

```csharp
public void SimulateMouseButton(MouseButtons button, bool down)
```

Writes a mouse button going down or up.

**Parameters**

- `button`
- `down`

**Exceptions**

- `AbyssException`: `button` is not one button.

### SimulateMouseMotion

```csharp
public void SimulateMouseMotion(float x, float y)
```

Writes the mouse moving by `x` and `y` pixels, down positive as the screen's are.

**Parameters**

- `x`
- `y`

### SimulateScroll

```csharp
public void SimulateScroll(float x, float y)
```

Writes the mouse's wheel turning by `x` and `y` lines.

**Parameters**

- `x`
- `y`

### SimulateGamepad

```csharp
public SimulatedGamepad SimulateGamepad(ushort vendor = 0)
```

Connects a gamepad that is not there, a pad from the next frame.

**Parameters**

- `vendor`: Its maker's number, as USB numbers them - 0x054C for one of Sony's - or zero for none.

### SetBloom

```csharp
public void SetBloom(ulong camera, CameraBloom? bloom)
```

Gives a camera of the game's the bloom `bloom` says, drawing it in HDR, or takes its bloom away for null (it goes on drawing in HDR). Writes nothing where it has that bloom already, so it may be asked every frame.

**Parameters**

- `camera`
- `bloom`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidCameraEffect` for an entity that is no camera, a strength, boost or threshold below nothing, a high pass or softness outside 0 to 1, a composite there is none of, a largest picture of no pixels, a spread of nothing, or a number that is not one.

### BloomOf

```csharp
public CameraBloom? BloomOf(ulong camera)
```

A camera of the game's bloom; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidCameraEffect` for an entity that is no camera.

### SetDepthOfField

```csharp
public void SetDepthOfField(ulong camera, CameraDepthOfField? depth)
```

Gives a camera of the game's the depth of field `depth` says, or takes it away for null. Writes nothing where it has that depth of field already, so it may be asked every frame: focused on what the player looks at, say.

**Parameters**

- `camera`
- `depth`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidCameraEffect` for an entity that is no camera, a mode there is none of, a focal distance, sensor, f-number or farthest depth of nothing or less, a widest blur below nothing, or a number that is not one but the farthest depth's infinity.

### DepthOfFieldOf

```csharp
public CameraDepthOfField? DepthOfFieldOf(ulong camera)
```

A camera of the game's depth of field; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidCameraEffect` for an entity that is no camera.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(string path)
```

Starts loading a prefab to instantiate: a `.prefab` under the assets, or a model (`models/pyramid.gltf`) whose import made a prefab. It is read off the frame with the meshes, materials and images it is drawn with, so an instance is drawn complete from its first frame.

**Parameters**

- `path`: The prefab or model, under the assets.

Loading the same prefab again returns the same id, held once more, as for a mesh path: release each load with [`World.Release`](abyss.core.world.md#release-5), and the prefab and what it is drawn with go once the last load is released and the last pending instance is built. [`World.StateOf`](abyss.core.world.md#stateof-6) reports progress. It comes from the pack a built game plays from when the pack has it, and otherwise from the folders beside it (a model's prefab from the editor's cache).

### LoadPrefab

```csharp
public PrefabId LoadPrefab(AssetGuid prefab)
```

Starts loading a prefab by its identity, which finds it wherever it has been moved. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `prefab`: The prefab's or the model's identity.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(PrefabRef prefab)
```

Starts loading the prefab a component names. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `prefab`: What the component holds: a prefab's or a model's identity.

**Exceptions**

- `ArgumentException`: It names no prefab.

### LoadPrefabs

```csharp
public IReadOnlyList<PrefabId> LoadPrefabs(string label)
```

Starts loading every addressable prefab and model with a label - in order of their paths - each held as [`World.LoadPrefab`](abyss.core.world.md#loadprefab) holds one, and each given back with [`World.Release`](abyss.core.world.md#release-5).

**Parameters**

- `label`: The label, matched exactly.

**Returns** The prefabs, none for a label no prefab has.

A label is given in a file's inspector, under its address; what else has the label - a texture, a material - is not a prefab, and is left out.

### LoadPrefabs

```csharp
public IReadOnlyList<PrefabId> LoadPrefabs(LabelName label)
```

Starts loading every addressable prefab and model carrying a label, by the name the build wrote for it - `Labels.Enemies`; see [`World.LoadPrefabs`](abyss.core.world.md#loadprefabs).

**Parameters**

- `label`: The label.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(PrefabAddress prefab)
```

Starts loading a prefab or a model by its key - `Addresses.Pyramid` - found by its identity wherever it is, then by its address; see [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `prefab`: The key the build wrote for an addressable prefab or model.

### StateOf

```csharp
public AssetState StateOf(PrefabId prefab)
```

How far a prefab's load is: [`AssetState.Loading`](abyss.core.assetstate.md) until it and what it is drawn with are here, [`AssetState.Loaded`](abyss.core.assetstate.md), [`AssetState.Failed`](abyss.core.assetstate.md) when it cannot be read - the log says why - and [`AssetState.Unloaded`](abyss.core.assetstate.md) once every load of it is given back.

**Parameters**

- `prefab`

### Release

```csharp
public void Release(PrefabId prefab)
```

Gives back one load of a prefab. With the last - and once every instance waiting for it is built - the prefab goes, and what it is drawn with goes as the instances made of it do.

**Parameters**

- `prefab`

**Exceptions**

- `InvalidOperationException`: Every load of it was given back already, or it was never loaded.

### Instantiate

```csharp
public ulong Instantiate(PrefabId prefab, Vector3 position, Quaternion rotation, ulong parent = 0, SceneId scene = default)
```

Instantiates a prefab now, between frames, and returns its top entity: at `position` with `rotation`, relative to `parent` when given, at the prefab's scale. A prefab still loading is instantiated once loaded, and the entity exists from then.

**Parameters**

- `prefab`: A prefab loaded or loading, and not released.
- `position`: Its position, relative to its parent if it has one.
- `rotation`: Its rotation, relative to its parent if it has one.
- `parent`: Its parent; zero for none.
- `scene`: The scene it belongs to and is unloaded with; [`SceneId.None`](abyss.core.sceneid.md#none) for none.

**Exceptions**

- `InvalidOperationException`: The prefab was released, or never loaded.

Systems use [`CommandBuffer.Instantiate`](abyss.core.commandbuffer.md#instantiate); this is for code between frames, where the caller has the world to itself. Despawning the returned entity despawns the whole instance.

### Prepare

```csharp
public ulong Prepare(ReadOnlySpan<(MeshId Mesh, MaterialId Material)> draws, ReadOnlySpan<ulong> instances)
```

Starts preparing what the game will draw: each mesh with its material, and each of `instances`, the top of a prefab's instance, drawn once where nobody sees it so what the GPU compiles to draw them is compiled before they are first seen. Gives the batch, which [`World.IsPrepared`](abyss.core.world.md#isprepared) asks after. The instances are the engine's from then on, and despawned with what the meshes were drawn on once the batch is done. What a game awaits is [`Prepare`](abyss.core.gamecode.md#prepare).

**Parameters**

- `draws`: Each mesh, with the material it is drawn with.
- `instances`: The top of each instance.

**Exceptions**

- `AbyssException`: A mesh or a material is unknown, or an instance is not there; nothing is started then.

### IsPrepared

```csharp
public bool IsPrepared(ulong batch)
```

Whether batch `batch` of [`Prepare`](abyss.core.world.md#prepare) is done; true for one never begun.

**Parameters**

- `batch`

### RegisterSettings\<T\>

```csharp
public ResourceType<T> RegisterSettings<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string name, string title, string file, in T start, string? parent = null) where T : unmanaged
```

Registers a project settings struct: as a component nothing has, so its fields are described and shown like a component's, and as the resource `T`, set to its starting value. The generator behind [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md) calls it from a game's or package's registration.

**Type parameters**

- `T`: The struct.

**Parameters**

- `fields`: Its measured field offsets.
- `hints`: What its fields' attributes say about showing them.
- `name`: Its full name, which its component is registered by.
- `title`: Its page's name in Project Settings.
- `file`: Its file under `settings`, without `.json`.
- `start`: Its starting value.
- `parent`: The file of the settings whose page its page is under; null for none.

**Returns** The resource, which [`World.Resource`](abyss.core.world.md#resourcet) also finds.

**Exceptions**

- `ArgumentException`: The title or file is reserved by the engine, or not a valid file name, or the page is under itself.
- `InvalidOperationException`: Other settings already have the file, or the title under the same page.

The same struct again returns its existing registration. The same struct rebuilt (a game's or package's scripts rebuilt, with the same full name) replaces it, whether or not [`World.ForgetTypesFrom`](abyss.core.world.md#forgettypesfrom) released the old one.

### RegisterSettings\<T\>

```csharp
public SettingsType RegisterSettings<T>(string name, string title, string file, SettingsShape shape, string? parent = null) where T : class, ISettingsData, new()
```

Registers project settings that are a class: what they start as, a new one's members written out, and their page and file. The generator behind [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md) calls it from a game's or package's registration; [`WorldSettings.Settings`](abyss.core.worldsettings.md#settingst) reads them.

**Type parameters**

- `T`: The class.

**Parameters**

- `name`: Its full name.
- `title`: Its page's name in Project Settings.
- `file`: Its file under `settings`, without `.json`.
- `shape`: Its members, described, and what a new one is.
- `parent`: The file of the settings whose page its page is under; null for none.

**Returns** The settings, described.

**Exceptions**

- `ArgumentException`: The title or file is reserved by the engine, or not a valid file name, or the page is under itself.
- `InvalidOperationException`: Other settings already have the file, or the title under the same page.

The same class again returns its existing registration. The same class rebuilt replaces it, as a struct's does.

### RegisterSettingsRules\<T\>

```csharp
public void RegisterSettingsRules<T>(SettingsRules<T> rules) where T : class, ISettingsData, new()
```

Registers what checks the settings class `T` past its attributes, which [`World.CheckSettings`](abyss.core.world.md#checksettings) runs. The generator behind [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md) calls it from the settings' registration, for each [`SettingsRules<T>`](abyss.core.settingsrules-1.md) beside them.

**Type parameters**

- `T`

**Parameters**

- `rules`

**Exceptions**

- `InvalidOperationException`: `T` is no settings registered in this world.

### CheckSettings

```csharp
public IReadOnlyList<SettingsProblem> CheckSettings(string file)
```

What is wrong with the settings kept in `file` as they are now: what their attributes ask, and what their rules say. The editor asks it as their file changes; a game that is built never does. Kept for [`World.SettingsProblems`](abyss.core.world.md#settingsproblems).

**Parameters**

- `file`

**Exceptions**

- `KeyNotFoundException`: No settings are kept in that file.

### KeyNames

```csharp
public IReadOnlyList<string>? KeyNames(string of)
```

The names of the keys the list marked [`KeysAttribute`](abyss.core.keysattribute.md) with `of` makes, as its settings are now, in its order; null where no list makes them.

**Parameters**

- `of`

### SettingsProblems

```csharp
public IReadOnlyList<SettingsProblem> SettingsProblems(string file)
```

What [`World.CheckSettings`](abyss.core.world.md#checksettings) last found wrong with the settings kept in `file`; empty for none, or none checked.

**Parameters**

- `file`

### SettingsTypes

```csharp
public IReadOnlyList<SettingsType> SettingsTypes()
```

The project's settings declared in code, described for an editor, in the order of their titles.

### UseSettings

```csharp
public IReadOnlyList<string> UseSettings(string file, string? json)
```

Makes the settings kept in `file` what their file's text says: what the project's file says as a game starts, and as the editor changes it.

**Parameters**

- `file`: The settings' file under `settings`, without `.json`.
- `json`: The file's text, or null for none, which is what they start as.

**Returns** What could not be read, to be said; empty where all of it could.

**Exceptions**

- `KeyNotFoundException`: No settings are kept in that file.

### SettingsBytes

```csharp
public byte[] SettingsBytes(string file)
```

The bytes the struct settings kept in `file` are now, as a game may have changed them.

**Parameters**

- `file`

**Exceptions**

- `KeyNotFoundException`: No settings are kept in that file.
- `InvalidOperationException`: The settings kept there are a class, which has no bytes.

### Settings\<T\>

```csharp
public ref T Settings<T>() where T : unmanaged
```

The project's settings `T` as they are now, to read and to change for this run: outside a system, where a system takes [`Res<T>`](abyss.core.res-1.md) or [`ResMut<T>`](abyss.core.resmut-1.md).

**Type parameters**

- `T`

**Exceptions**

- `InvalidOperationException`: `T` is no settings registered in this world.

### CastRay

```csharp
public RayHit[] CastRay(Vector3 origin, Vector3 direction)
```

The entities whose drawn meshes and sprites a ray passes through, each once, what is drawn over the rest first: what a click in the editor's Scene panel picks from.

**Parameters**

- `origin`: Where the ray starts, in world space.
- `direction`: Which way it goes, of any length.

What is drawn is what can be hit: a hidden or disabled entity, a mesh on a layer the engine's camera does not see, a side of a surface its material does not draw, and where a sprite's image is clear are passed through. Sprites are drawn over everything 3D, so they come first, the one furthest along +Z first, as it is drawn over the others; then meshes, nearest first. See `abyss_core::pick`. A direction with no length hits nothing.

### SeenIn

```csharp
public ulong[] SeenIn(in Lens lens, Vector2 from, Vector2 to)
```

The entities visible in the rectangle from `from` to `to` of the view `lens` sees, each once, in no order: what a rectangle dragged in the editor's Scene panel selects from.

**Parameters**

- `lens`: How the view sees.
- `from`: One corner of the rectangle, from the view's top-left corner, in the lens's units.
- `to`: The opposite corner.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without editor-only features (`AbyssStatus.NotInBuiltGame`).

An entity counts when some pixel in the rectangle shows it in front of everything else drawn there; part of it is enough, and what is hidden behind something is not counted. What is drawn is what a ray can hit (see [`World.CastRay`](abyss.core.world.md#castray)), and only that hides anything; a sprite hides what it is drawn over, since a ray hits it first. See `abyss_core::seen`.

### MoveComponent

```csharp
public ComponentMove MoveComponent(ComponentId from, ComponentId to)
```

Moves every entity's `from` onto `to`, field by field by name, and removes `from`.

**Parameters**

- `from`
- `to`

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentNotPlainData` unless both were declared from C\#.

What happens to a game's component when its C\# is rebuilt with the editor open. A field of the same kind is copied; one of another kind is converted, as typing its number in the Inspector would; one the new component lacks is dropped and listed in [`ComponentMove.Dropped`](abyss.core.componentmove.md#dropped); and one only the new component has starts at its initializer ([`World.StartOf`](abyss.core.world.md#startof)), else zero. So a component kept from a scene while undeclared gets what the file left out, as a load would give it.

A field's former name is used when its own is gone: `to`'s [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md) names are passed to the engine, and a value under an old name goes to the field that has it now ([`ComponentMove.Renamed`](abyss.core.componentmove.md#renamed)); a name still present wins.

It covers every entity with the component, disabled or not. Structural: chunks resolved before it are stale.

### StripComponent

```csharp
public int StripComponent(ComponentId component)
```

Takes a component declared from C\# off every entity that carries it, switched off or not.

**Parameters**

- `component`

**Returns** How many entities carried it.

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentNotPlainData` unless it was declared from C\#.

Its values go with it, and its name finds nothing afterwards; see [`World.KeepMissing`](abyss.core.world.md#keepmissing) to keep them. A structural change when it took anything, so chunks resolved before it are stale.

### KeepMissing

```csharp
public int KeepMissing(ComponentId component)
```

Keeps a C\#-declared component, with its values, on every entity that has it, once no code declares it.

**Parameters**

- `component`

**Returns** How many entities have it.

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentNotPlainData` unless it was declared from C\#.

Afterward its name finds nothing ([`World.ComponentByName`](abyss.core.world.md#componentbyname)) and Add Component omits it. It keeps its name ([`World.NameOf`](abyss.core.world.md#nameof)), scenes write it with its values, and a scene opened meanwhile puts what it says into it ([`World.MissingNamed`](abyss.core.world.md#missingnamed)). Once a component with that name, or claiming it as a former name, is declared again, [`World.MoveComponent`](abyss.core.world.md#movecomponent) moves its values over.

### KeepMissing

```csharp
public ComponentId KeepMissing(string name, IReadOnlyList<MissingField> fields)
```

Makes a component to hold what a scene says about one no code declares, and keeps it missing, as [`World.KeepMissing`](abyss.core.world.md#keepmissing) keeps one a rebuild left behind.

**Parameters**

- `name`: The component's name in the scene.
- `fields`: Each field the scene gives it.

**Returns** The component, on no entity yet.

Each field is made of doubles, as many as the scene holds, exact for any value except a 64-bit integer past 2^53; a text field is a [`SharedText`](abyss.core.sharedtext.md); and a field naming a file, a game string or an entity is integers with its [`MissingField.Hint`](abyss.core.missingfield.md#hint), so the identity is kept to the last bit and a scene writes it back as the file, string or entity. Once a component with the name is declared, [`World.MoveComponent`](abyss.core.world.md#movecomponent) carries each field across by name, converted, and fields the scene did not name start at zero, as when it was written.

Numbers and text only: a component holding an enum is not made; see [`SceneField.Choice`](abyss.core.scenes.scenefield.md#choice).

### MissingNamed

```csharp
public ComponentId? MissingNamed(string name)
```

The component kept for a name no code declares any more, or null if there is none.

**Parameters**

- `name`: What it was called.

The latest, where more than one is kept by one name.

### IsMissing

```csharp
public bool IsMissing(ComponentId component)
```

Whether a component is one no code declares any more; see [`World.KeepMissing`](abyss.core.world.md#keepmissing).

**Parameters**

- `component`

### ForgetTypesFrom

```csharp
public int ForgetTypesFrom(Assembly assembly)
```

Lets go of every type from `assembly` that registered a component here, so that the assembly can be unloaded: what loading a rebuilt game does to the one it replaces.

**Parameters**

- `assembly`

**Returns** How many types it let go of.

The components stay registered, as a world cannot take a registration back, but [`World.Component`](abyss.core.world.md#componentt) no longer finds them by those types. The project settings it declared and its plugins' resources are let go of, the resources' values with the entities holding them.

### AdoptTypes

```csharp
public int AdoptTypes(Assembly old, Func<Type, Type?> twinOf)
```

Hands everything `old`'s types registered here to their twins, as `twinOf` names them: the same build's types loaded again. Each component, resource, animation event, project setting and data asset kind is found by its twin from then on, under its existing registration; `old`'s services are removed and disposed.

**Parameters**

- `old`: The load whose types registered what is handed across.
- `twinOf`: A type's twin in the new load (same full name, and for a generic built from `old`'s types, one built from their twins), or null when the new load has none. Called for every type that registered something here and belongs to `old` or is built from its types.

**Returns** How many types were handed across.

**Exceptions**

- `ArgumentException`: A type has no twin; nothing is handed across then.

The editor does this at every Play: it reloads the game's scripts so static fields start as in a standalone game. Registering the fresh types again would add a component of each kind at every Play, which a world never removes; handing them across registers and moves nothing.

Only for the same build: two loads of one `Module.ModuleVersionId`, whose types have the same layout, which the caller ensures. A rebuilt game's types are registered afresh and their values moved; see [`World.MoveComponent`](abyss.core.world.md#movecomponent) and [`World.ForgetTypesFrom`](abyss.core.world.md#forgettypesfrom).

### Networked

```csharp
public ComponentType<Networked> Networked()
```

The engine's [`Networked`](abyss.core.networked.md), bound to this world.

**Exceptions**

- `InvalidOperationException`: The managed mirror and the engine disagree about its layout.

### RegisterResource\<T\>

```csharp
public ResourceType<T> RegisterResource<T>(string? name = null) where T : unmanaged
```

Registers `T` as a resource type, singleton data with no entity, plain data as a component is; [`World.InsertResource`](abyss.core.world.md#insertresourcet) gives it a value.

**Type parameters**

- `T`

**Parameters**

- `name`: What it is called; defaults to the type's name.

Once a type and a name: registering again gives back the same resource, so a plugin built at every Play keeps one, as Bevy never takes an id back (bevy\_ecs 0.20.1, `src/component/register.rs:285`). A game's scripts built again are other types, so a resource whose fields changed is new.

### Resource\<T\>

```csharp
public ResourceType<T> Resource<T>(string? name = null) where T : unmanaged
```

The resource `T` was registered as under a name; see [`World.RegisterResource`](abyss.core.world.md#registerresourcet).

**Type parameters**

- `T`

**Parameters**

- `name`: What it was called; defaults to the type's name.

**Exceptions**

- `InvalidOperationException`: `T` is not registered as a resource under that name in this world.

### InsertResource\<T\>

```csharp
public void InsertResource<T>(ResourceType<T> resource) where T : unmanaged
```

Gives the resource a zero-initialized value, replacing any existing one. The first insertion spawns the entity holding it, so outstanding chunks are stale.

**Type parameters**

- `T`

**Parameters**

- `resource`

### RemoveResource\<T\>

```csharp
public bool RemoveResource<T>(ResourceType<T> resource) where T : unmanaged
```

Removes the resource's value. Returns whether there was one.

**Type parameters**

- `T`

**Parameters**

- `resource`

### HasResource\<T\>

```csharp
public bool HasResource<T>(ResourceType<T> resource) where T : unmanaged
```

Whether the resource currently holds a value.

**Type parameters**

- `T`

**Parameters**

- `resource`

### ResourceValue\<T\>

```csharp
public ref T ResourceValue<T>(ResourceType<T> resource) where T : unmanaged
```

Reads and writes a resource outside a system, in place in native memory, valid until the world changes shape. A system declares its resources and takes [`Res<T>`](abyss.core.res-1.md)/[`ResMut<T>`](abyss.core.resmut-1.md) instead.

**Type parameters**

- `T`

**Parameters**

- `resource`

**Exceptions**

- `AbyssException`: Borrow checking is on and something else holds the resource.

With [`World.BorrowChecking`](abyss.core.world.md#borrowchecking) on, the borrow is checked at the call only, as a `ref T` outlives any scope: use [`World.BorrowResource`](abyss.core.world.md#borrowresourcet) where the borrow must last as long as the reference.

### BorrowResource\<T\>

```csharp
public ResourceBorrow<T> BorrowResource<T>(ResourceType<T> resource) where T : unmanaged
```

Takes an exclusive borrow of a resource and holds it until the borrow is disposed, the counterpart of `using var chunks = query.Resolve();`. Prefer it to [`World.ResourceValue`](abyss.core.world.md#resourcevaluet) where the reference is kept for more than one statement.

**Type parameters**

- `T`

**Parameters**

- `resource`

**Exceptions**

- `AbyssException`: Borrow checking is on and something else holds the resource.

### SetSceneDraw

```csharp
public SceneDraw SetSceneDraw(SceneDraw draw)
```

Has the Scene panel's camera draw the scene as `draw` says, and says how it is drawn: as asked, or shaded where the GPU draws no lines, before the renderer has its device, and in a world with no renderer.

**Parameters**

- `draw`

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Asked again the same, the world writes nothing, so the editor asks at every frame: a draw asked for before the renderer had its device is drawn once it has. See `abyss_core::scene_draw`.

### SetSceneGrid

```csharp
public void SetSceneGrid(bool shown, bool upright)
```

Has the Scene panel draw its grid, or not: lines across the ground a unit apart, every tenth stronger, fading out, at a tenth, ten or a hundred units apart as the camera is closer to or further from the ground, hidden by what stands on it; upright on the XY plane for the 2D view.

**Parameters**

- `shown`: Whether it is drawn.
- `upright`: Whether it stands on the XY plane, for the 2D view, rather than lies on the ground.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Seen by the Scene panel's camera alone, never a game's, and made the first time it is asked for; asked again the same, the world writes nothing, so the editor asks at every frame. Nothing in a world with no renderer. See `abyss_core::scene_grid`.

### DrawInScene

```csharp
public void DrawInScene(string name, ReadOnlySpan<Vector3> triangles, Vector4 fill, ReadOnlySpan<Vector3> lines, Vector4 lineColor)
```

Draws `triangles` (three corners each) in `fill` and `lines` (two corners each) in `lineColor` in the Scene panel under `name`, replacing what was drawn under that name: how a plugin shows what it computed, such as a navmesh's floor and edges.

**Parameters**

- `name`
- `triangles`
- `fill`
- `lines`
- `lineColor`

**Exceptions**

- `AbyssException`: In a game's executable, which is built without editor-only features (`AbyssStatus.NotInBuiltGame`).

It is drawn in the world, like the grid: hidden by what is in front, unlit and blended, with the triangles pulled slightly toward the camera so a floor drawn on the scene's floor shows over it; lines are not, so raise them where they lie on a surface. Colors are sRGB red, green, blue and alpha, as the editor's interface uses.

It belongs to the engine: only the Scene panel's camera sees it, never a game's; it is never saved, restored by Stop, selected or listed. Corners past the last whole triangle or line are ignored. It does nothing in a world without a renderer; see `abyss_core::scene_drawing`. Engine thread. Releasing or reloading a game's scripts removes everything drawn, and the rebuilt plugins draw again.

### DrawInScene2D

```csharp
public void DrawInScene2D(string name, ReadOnlySpan<Vector2> triangles, Vector4 fill, ReadOnlySpan<Vector2> lines, Vector4 lineColor, float depth)
```

Draws like [`DrawInScene`](abyss.core.world.md#drawinscene), but flat, for a 2D game: `triangles` and `lines` on the XY plane at `depth` along Z, over the scene's 2D content (sprites and Tilemaps) and under its gizmos, such as a 2D navmesh over the floor it was baked from.

**Parameters**

- `name`
- `triangles`
- `fill`
- `lines`
- `lineColor`
- `depth`

**Exceptions**

- `AbyssException`: In a game's executable (`AbyssStatus.NotInBuiltGame`).

The Scene panel's 2D camera draws a scene's sprites over everything in the world, so a drawing in the world would sit under the floor it shows. A flat drawing is drawn by that camera after all the scene's 2D content, whatever its sorting layers and orders, transparent where its colors are; `depth` orders it among other flat drawings and keeps it in the camera's range. It shares names with [`DrawInScene`](abyss.core.world.md#drawinscene), so one replaces the other, and [`World.ForgetSceneDrawing`](abyss.core.world.md#forgetscenedrawing) removes either. Engine thread.

### ForgetSceneDrawing

```csharp
public void ForgetSceneDrawing(string name)
```

Takes away what was drawn in the Scene panel under `name`; nothing where nothing was. Engine thread.

**Parameters**

- `name`

**Exceptions**

- `AbyssException`: In a game's executable (`AbyssStatus.NotInBuiltGame`).

### SetSceneLighting

```csharp
public void SetSceneLighting(bool shown)
```

Has the Scene panel lit by the scene's own lights, its 2D lights and its sky's light included, as the game is, or by the editor's own lights, its 2D art drawn as it is: a dark level worked on in the light. A game's cameras are lit whatever it says.

**Parameters**

- `shown`

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Asked again the same, the world writes nothing, so the editor asks at every frame. See `abyss_core::scene_lighting`.

### SetSceneSky

```csharp
public void SetSceneSky(bool shown)
```

Has the Scene panel draw the sky the game's camera draws behind the scene - its Sky or its Skybox, of the camera drawn first - or its clear color. An orthographic view leaves a Skybox out, which only a perspective shows.

**Parameters**

- `shown`

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Asked again the same, the world writes nothing, so the editor asks at every frame. See `abyss_core::scene_sky`.

### DrawnVariants

```csharp
public IReadOnlyList<DrawnVariant> DrawnVariants()
```

The variants drawing has asked the game's shaders for since this was last asked, each once.

Bevy composes a shader for each set of switches - shader defs - a draw asks for: the mesh's attributes, the camera's settings, the lights, the pass. A built game draws its shaders from SPIR-V compiled ahead for exactly those, so the editor takes them as they are drawn and compiles them ([`World.ShaderCompiler`](abyss.core.world.md#shadercompiler)).

### ForgetVariants

```csharp
public void ForgetVariants(string path)
```

Forgets which variants of a shader drawing has asked for, so [`World.DrawnVariants`](abyss.core.world.md#drawnvariants) tells each again the next time it is drawn: what the editor does when its variants are cleared.

**Parameters**

- `path`: The shader, relative to the `shaders` folder.

### UseCompiledShaders

```csharp
public void UseCompiledShaders(bool on)
```

Draws every game shader from its compiled variants, as a built game does, or from its text again.

**Parameters**

- `on`: Whether to draw from compiled variants.

While on, a shader is drawn from the variants [`UseCompiledVariants`](abyss.core.world.md#usecompiledvariants) gave it - none until then - and a variant nobody compiled draws magenta and is said in the log, as `shader`, with how it differs from the nearest compiled one.

### UseCompiledVariants

```csharp
public bool UseCompiledVariants(string path, IReadOnlyList<CompiledVariant> variants)
```

Gives a shader the compiled variants it is drawn from while [`World.UseCompiledShaders`](abyss.core.world.md#usecompiledshaders) is on, in place of any it had; and says whether it is - while off, the files are not read.

**Parameters**

- `path`: The shader, relative to the `shaders` folder.
- `variants`: Each variant's switches and SPIR-V file.

**Exceptions**

- `AbyssException`: A file cannot be read.

### ShaderCompiler

```csharp
public ShaderCompiler ShaderCompiler(ShaderTarget target = Native)
```

A compiler of the game's shaders as their files are now, against Bevy's shader library as this world holds it, for `target`: a desktop's GPU or a phone's, the same on whatever computer compiles, or a browser's for a game built for the web. Dispose of it when done.

**Parameters**

- `target`: What the variants it compiles are for.

**Exceptions**

- `AbyssException`: The world has no assets, or a file in the `shaders` folder cannot be read.

### Set\<T\>

```csharp
public void Set<T>(MaterialId material, ShaderParameter<T> parameter, T value) where T : unmanaged
```

Sets a material's value by its key, which the build writes from the shader: `world.Set(material, Shaders.Glow.Speed, 2f)`. A vector is all of it, a matrix row by row as [`World.SetMatrix`](abyss.core.world.md#setmatrix) takes one.

**Type parameters**

- `T`

**Parameters**

- `material`
- `parameter`
- `value`

**Exceptions**

- `AbyssException`: The material runs no shader, or one that does not take this value: a key of another shader's.

For everything drawn with the material, as [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) is: to change one entity's alone, give it a copy first ([`World.CopyMaterial`](abyss.core.world.md#copymaterial)). Makes no garbage, so a system may set it every frame.

### Get\<T\>

```csharp
public T Get<T>(MaterialId material, ShaderParameter<T> parameter) where T : unmanaged
```

What a material's value holds, by its key: `world.Get(material, Shaders.Glow.Speed)`.

**Type parameters**

- `T`

**Parameters**

- `material`
- `parameter`

**Exceptions**

- `AbyssException`: As [`World.Set`](abyss.core.world.md#sett).
- `InvalidOperationException`: The material's shader holds the value as another type.

### SetTexture

```csharp
public void SetTexture(MaterialId material, ShaderTexture texture, ImageId? image)
```

Sets a material's texture by its key, or clears it to none: `world.SetTexture(material, Shaders.Water.Ripples, image)`.

**Parameters**

- `material`
- `texture`
- `image`

**Exceptions**

- `AbyssException`: As [`World.SetTexture`](abyss.core.world.md#settexture-1).

### LoadShader

```csharp
public ShaderId LoadShader(string path)
```

Reads a shader out of the game's `shaders` folder, beside its assets.

**Parameters**

- `path`: Relative to the `shaders` folder.

**Exceptions**

- `AbyssException`: The path leaves the folder, the file cannot be read, or what it takes cannot be: a binding 0 that is not a uniform struct, a value that is not a number, a vector or a matrix, or more than 256 bytes of them.

A WESL fragment shader whose entry point is `fragment`, taking Bevy's `VertexOutput`. Its values are the struct at `@group(constants::MATERIAL_BIND_GROUP) @binding(0)`: up to 256 bytes of 32-bit numbers, vectors of them and 4x4 matrices. Its textures are `texture_2d<f32>` at bindings 1, 3, 5 and 7, each followed by its sampler. A value starts at what `@default` before it says (`@default(0.5) roughness: f32,`), else at zero, or white for a color, marked `@color` or `@hdr_color`; `@range(min, max)` gives a number a slider. It may `import` Bevy's shader library (`bevy_pbr::render::pbr_functions` lights as Bevy does) and the game's other shader files by path (`import package::noise::noise;` for `noise.wesl`).

It is read immediately, not when the asset server gets to it, so its values are known on the next line. The renderer compiles it when it is first drawn with, and logs any error then. Loading one file twice gives one id.

```csharp
ShaderId water = world.LoadShader(Shaders.Water);   // shaders/water.wesl, by the key the build writes
MaterialId sea = world.CreateMaterial(water);
world.SetFloat(sea, "speed", 2f);
commands.SetMaterial(entity, sea);
```

### LoadShader

```csharp
public ShaderId LoadShader(ShaderAddress shader)
```

Reads the shader a key names ([`World.LoadShader`](abyss.core.world.md#loadshader)): its file by its identity, where the world has been told where that is ([`World.UseAssetIndex`](abyss.core.world.md#useassetindex)), and otherwise by its address, its path in the shaders folder.

**Parameters**

- `shader`: The key the build wrote for one of the game's shaders, or a package's.

**Exceptions**

- `AbyssException`: As for [`World.LoadShader`](abyss.core.world.md#loadshader).

### ReloadShader

```csharp
public bool ReloadShader(string path)
```

Reads a shader file again, if it has been read, and says whether it had.

**Parameters**

- `path`: Relative to the `shaders` folder.

**Exceptions**

- `AbyssException`: The file cannot be read, or what it takes cannot be.

What the editor does when a shader is saved. Replaced in place: every material running it keeps each value whose name, kind and size are unchanged, and a new value starts as the file says. A file whose values cannot be read leaves the shader as it was.

### LayoutOf

```csharp
public ShaderLayout LayoutOf(ShaderId shader)
```

What a shader takes.

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: No shader has that id, or it was released and has gone.

### LayoutOf

```csharp
public ShaderLayout LayoutOf(MaterialId material)
```

What a material's shader takes.

**Parameters**

- `material`

**Exceptions**

- `InvalidOperationException`: The material is Bevy's own surface, which runs no shader.
- `AbyssException`: No material has that id.

### CreateMaterial

```csharp
public MaterialId CreateMaterial(ShaderId shader)
```

Makes a material that runs a shader, its values what the shader says they start as.

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: No shader has that id, or it was released and has gone.

An ordinary [`MaterialId`](abyss.core.materialid.md): given to an entity by [`CommandBuffer.SetMaterial`](abyss.core.commandbuffer.md#setmaterial) or [`CommandBuffer.SetMesh`](abyss.core.commandbuffer.md#setmesh), copied by [`World.CopyMaterial`](abyss.core.world.md#copymaterial) and let go of by [`World.Release`](abyss.core.world.md#release-2). Its values are set by the keys the build writes from the shader - [`World.Set`](abyss.core.world.md#sett) and [`World.SetTexture`](abyss.core.world.md#settexture) with `Shaders.Glow.Speed` - or by the names it gives them, [`World.SetFloat`](abyss.core.world.md#setfloat), [`World.SetVector`](abyss.core.world.md#setvector), [`World.SetColor`](abyss.core.world.md#setcolor) and [`World.SetTexture`](abyss.core.world.md#settexture-1), rather than by a [`MaterialSpec`](abyss.core.materialspec.md), which only Bevy's own surface has.

### PathOf

```csharp
public string PathOf(ShaderId shader)
```

What file a shader was read from, relative to the `shaders` folder.

**Parameters**

- `shader`

### StateOf

```csharp
public AssetState StateOf(ShaderId shader)
```

How far along a shader is: [`AssetState.Loaded`](abyss.core.assetstate.md) from the moment it is read.

**Parameters**

- `shader`

### Release

```csharp
public void Release(ShaderId shader)
```

Lets go of a shader: it stays while a material runs it. See [`World.Release`](abyss.core.world.md#release-1).

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### ShaderOf

```csharp
public ShaderId? ShaderOf(MaterialId material)
```

The shader a material runs, or null for one that is Bevy's own surface.

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: No material has that id.

### SetFloat

```csharp
public void SetFloat(MaterialId material, string name, float value)
```

Sets a material's value of one float, by the name its shader gives it.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: The material runs no shader, its shader takes no value of that name, or the value is not one number.

For everything drawn with the material, as [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) is.

### SetInt

```csharp
public void SetInt(MaterialId material, string name, int value)
```

Sets a material's value of one 32-bit integer, signed or not, by name.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### SetVector

```csharp
public void SetVector(MaterialId material, string name, Vector4 value)
```

Sets a material's vector value, by name: as many of the vector's numbers as the value holds.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat), or a value that is not a vector of floats.

A `vec2` takes X and Y, a `vec3` X, Y and Z, a `vec4` all four.

### SetVector

```csharp
public void SetVector(MaterialId material, string name, Vector2 value)
```

Sets a material's `vec2` value, by name.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

### SetVector

```csharp
public void SetVector(MaterialId material, string name, Vector3 value)
```

Sets a material's `vec3` value, by name.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

### SetColor

```csharp
public void SetColor(MaterialId material, string name, Vector4 color)
```

Sets a material's color, by name: red, green, blue, and alpha where it has one.

**Parameters**

- `material`
- `name`
- `color`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

Linear, as every color a material holds is.

### SetMatrix

```csharp
public void SetMatrix(MaterialId material, string name, Matrix4x4 value)
```

Sets a material's 4x4 matrix value, by name, row by row as .NET writes a matrix.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat), or a value that is not a 4x4 matrix.

WGSL's matrices are columns, so this crosses the transpose: what a shader multiplies a column vector by is what `Vector4.Transform` does here.

### GetFloat

```csharp
public float GetFloat(MaterialId material, string name)
```

What a material's float value holds, by name.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### GetInt

```csharp
public int GetInt(MaterialId material, string name)
```

What a material's integer value holds, by name.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### GetVector

```csharp
public Vector4 GetVector(MaterialId material, string name)
```

What a material's vector value holds, by name, its numbers past the value's zero.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

### SetAlphaMode

```csharp
public void SetAlphaMode(MaterialId material, AlphaKind alpha)
```

Says how a material running a shader is drawn over what is behind it, as [`MaterialSpec.Transparency`](abyss.core.materialspec.md#transparency) does for Bevy's own surface: opaque, as it starts; cut out ([`AlphaKind.Mask`](abyss.core.alphakind.md)), where its shader `discard`s a pixel; or blended, premultiplied, added or multiplied, drawn after everything opaque.

**Parameters**

- `material`
- `alpha`

**Exceptions**

- `AbyssException`: The material runs no shader, or the mode is none there is.

**A cut-out material casts the shadow of what it keeps:** its depth and shadows are drawn with its own shader, Bevy's `PREPASS_PIPELINE` defined, discarding as its main pass does (the Lit Shader template shows how); every other material's with Bevy's own. A UI material is always blended.

### AlphaModeOf

```csharp
public AlphaKind AlphaModeOf(MaterialId material)
```

How a material running a shader is drawn over what is behind it; see [`World.SetAlphaMode`](abyss.core.world.md#setalphamode).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: The material runs no shader.

### SetDoubleSided

```csharp
public void SetDoubleSided(MaterialId material, bool on)
```

Says whether a material running a shader is drawn from both sides, as Bevy's own surface's [`MaterialSpec.DoubleSided`](abyss.core.materialspec.md#doublesided) does: its back faces drawn too, in its shadows as well, where one drawn from one side, as it starts, has them culled.

**Parameters**

- `material`
- `on`

**Exceptions**

- `AbyssException`: The material runs no shader.

A back face takes the normal of its front: a shader lighting one turns it round, as the Lit Shader template does with `pbr_functions::prepare_world_normal`.

### IsDoubleSided

```csharp
public bool IsDoubleSided(MaterialId material)
```

Whether a material running a shader is drawn from both sides; see [`World.SetDoubleSided`](abyss.core.world.md#setdoublesided).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: The material runs no shader.

### SetTexture

```csharp
public void SetTexture(MaterialId material, string name, ImageId? image)
```

Gives a material's texture an image, by the name its shader binds it by; null takes it away.

**Parameters**

- `material`
- `name`
- `image`

**Exceptions**

- `AbyssException`: The material runs no shader, its shader binds no texture of that name, or no image has that id.

A slot with no image samples white.

### SetWords

```csharp
public void SetWords(MaterialId material, string name, ReadOnlySpan<uint> words)
```

Sets a material's value by name as the 32-bit words its shader reads: a float's bits, or an integer's, one for each of its numbers.

**Parameters**

- `material`
- `name`
- `words`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat), or a count the value does not hold.

What the typed setters come to, for a caller that has the value's kind from its [`ShaderLayout`](abyss.core.shaderlayout.md).

### WordsOf

```csharp
public uint[] WordsOf(MaterialId material, string name)
```

What a material's value holds, by name, as the 32-bit words its shader reads.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### Text

```csharp
public SharedText Text(string? text)
```

A text holding `text`, to put in a component's [`SharedText`](abyss.core.sharedtext.md) field: the one already made if an equal text is held, a new one otherwise; empty for an empty string. See [`SharedText`](abyss.core.sharedtext.md) for how long it lives.

**Parameters**

- `text`

### Text

```csharp
public SharedText Text(ref SharedTextHandler text)
```

A text an interpolated string writes, `world.Text($"Score {score}")`, as [`World.Text`](abyss.core.world.md#text) makes one: written from a buffer it borrows, so no string is made, nor anything else.

**Parameters**

- `text`

### Text

```csharp
public SharedText Text(scoped ReadOnlySpan<char> text)
```

A text holding `text`, from a buffer of the caller's, as [`World.Text`](abyss.core.world.md#text) makes one: nothing is made in C\#.

**Parameters**

- `text`

### TextOf

```csharp
public string TextOf(SharedText text)
```

The string a text holds: empty for [`SharedText.Empty`](abyss.core.sharedtext.md#empty).

**Parameters**

- `text`

**Exceptions**

- `AbyssException`: Its text was let go of, nothing holding it; see [`SharedText`](abyss.core.sharedtext.md).

### TryTextOf

```csharp
public string? TryTextOf(SharedText text)
```

The string a text holds, or null for one let go of.

**Parameters**

- `text`

### SetSky

```csharp
public void SetSky(ulong camera, CameraSky? sky)
```

Gives a camera of the game's - a scene's camera - the sky `sky` says, or takes its sky away for null, its clear color showing again. Writes nothing where it has that sky already, so it may be asked every frame: a sky going from day to dusk, say.

**Parameters**

- `camera`
- `sky`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidSky` for an entity that is no camera, a horizon reaching less than a degree or past 90, a glow's exponent below 1, or a number that is not one.

### SkyOf

```csharp
public CameraSky? SkyOf(ulong camera)
```

The sky a camera of the game's has; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidSky` for an entity that is no camera.

### LoadCubemap

```csharp
public ImageId LoadCubemap(ImageAddress image)
```

Starts loading the cubemap an image is imported as, by its key - `Addresses.Skies.Day` - and returns the id it will be known by, for a camera's [`CameraSkybox`](abyss.core.cameraskybox.md): its own, apart from the flat image the same file is, which a material draws.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadCubemap

```csharp
public ImageId LoadCubemap(string path)
```

Starts loading the cubemap the image at `path` is imported as and returns the id it will be known by. Only its import is read, the editor's or a pack's, and nothing is in it until one is in hand, or where the image is imported as another Texture Type.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path would escape the asset root.

### SetSkybox

```csharp
public void SetSkybox(ulong camera, CameraSkybox? sky)
```

Gives a camera of the game's - a scene's camera - the skybox `sky` says, or takes its skybox away for null, its clear color showing again. Writes nothing where it has that skybox already, so it may be asked every frame: a sky turning slowly, say.

**Parameters**

- `camera`
- `sky`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidSky` for an entity that is no camera, an image that is no cubemap [`World.LoadCubemap`](abyss.core.world.md#loadcubemap) gave, a brightness or a light below none, or a number that is not one.

### SkyboxOf

```csharp
public CameraSkybox? SkyboxOf(ulong camera)
```

The skybox a camera of the game's has; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidSky` for an entity that is no camera.

### UseSortingLayers

```csharp
public void UseSortingLayers(SortingLayers layers)
```

Sorts sprites by the game's sorting layers from the next frame drawn: what the editor tells the world as Project Settings changes them, and a game as it starts.

**Parameters**

- `layers`

**Exceptions**

- `AbyssException`: The engine cannot use the list, saying why; it keeps the one it had.

### SortingLayerNamed

```csharp
public uint? SortingLayerNamed(string name)
```

The identity of the game's sorting layer called `name`, which a sprite's `SortingOrder` keeps in its `layer`; null where the list has none so called.

**Parameters**

- `name`

### SplineHandles

```csharp
public static (Vector3 In, Vector3 Out)[] SplineHandles(IReadOnlyList<SplineKnot> knots, bool closed)
```

The handles each of `knots` is curved by, In and Out, as offsets from it, its mode applied, for a spline `closed` or not: what its curve is drawn with, and what a knot changed to Mirrored or Broken starts from so its curve stays as it was.

**Parameters**

- `knots`
- `closed`

### SplineShape

```csharp
public static Vector3[] SplineShape(IReadOnlyList<SplineKnot> knots, bool closed, int steps)
```

The points of the curve `knots` make, `steps` to each span, from the first knot to the last - or round to the first again, `closed` - in their space: what the Scene view picks a spline's curve by.

**Parameters**

- `knots`
- `closed`
- `steps`

### SplineKnotsOf

```csharp
public static List<SplineKnot>? SplineKnotsOf(ReadOnlySpan<byte> json)
```

A Spline's knots as their JSON's UTF-8 says them, as the engine writes its `knots` choice; null for anything else.

**Parameters**

- `json`

### SplineKnotsWritten

```csharp
public static string SplineKnotsWritten(IEnumerable<SplineKnot> knots)
```

A Spline's knots written as the engine reads its `knots` choice.

**Parameters**

- `knots`

### StyleProperties

```csharp
public IReadOnlyList<StyleProperty> StyleProperties()
```

Every property a stylesheet's rule can set, as bevy\_flair has them, with what each is and starts as.

**Exceptions**

- `AbyssException`: The world has no interface.

### StyleRuleValues

```csharp
public IReadOnlyList<StyleValue> StyleRuleValues(string text, int rule)
```

What the rule at `rule` among the rules of the sheet whose text is `text` sets, each property once, as it sets it last.

**Parameters**

- `text`
- `rule`

**Exceptions**

- `AbyssException`: The world has no interface.

### EditStyleSheet

```csharp
public (string Text, bool Done) EditStyleSheet(string text, string edit)
```

The sheet whose text is `text` with `edit` - one of [`StyleSheetText`](abyss.core.stylesheettext.md)'s - done to it; or why it cannot be.

**Parameters**

- `text`
- `edit`

**Returns** The text edited and true, or why it cannot be and false.

**Exceptions**

- `AbyssException`: The world has no interface.

### StyleValueProblem

```csharp
public string? StyleValueProblem(string css, string value)
```

Why `value` is no value of the property `css` bevy\_flair reads, or null where it is one.

**Parameters**

- `css`
- `value`

**Exceptions**

- `AbyssException`: The world has no interface.

### SetSun

```csharp
public void SetSun(ulong light, LightSun? sun)
```

Makes a directional light of the game's - a scene's directional light - the sun `sun` says, or no sun for null. Writes nothing where it is so already, so it may be asked every frame: a disk swelling as the sun sets, say.

**Parameters**

- `light`
- `sun`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no directional light, a light that is a moon, a disk not wider than nothing or wider than 90 degrees, a brightness, a glare or shafts less than nothing, or a number that is not one.

### SunOf

```csharp
public LightSun? SunOf(ulong light)
```

The sun a directional light of the game's is; null where it is none.

**Parameters**

- `light`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidLight` for an entity that is no directional light.

### RegisterSystem

```csharp
public SystemId RegisterSystem(string name, ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters = null, ReadOnlySpan<ResourceTerm> resources = null)
```

Declares a system by the access it will take, validated as a query's would be, so a shape a query would reject is refused here rather than mid-frame.

**Parameters**

- `name`: Display name, used in conflict diagnostics.
- `terms`: The components the system reads and writes: none for one that only reads the devices or the network, or records commands.
- `filters`: Presence constraints narrowing which entities it applies to.
- `resources`: The resources the system reads and writes.

### ClearSystems

```csharp
public void ClearSystems()
```

Removes every registered system. Ids are not stable across this call.

### ClearSystemsAfter

```csharp
public void ClearSystemsAfter(int count)
```

Removes every system registered after the first `count`, keeping those with their ids: what Stop does, the game's going and the engine's and what always runs staying. Take the count from [`World.SystemCount`](abyss.core.world.md#systemcount) before registering what is to go.

**Parameters**

- `count`

**Exceptions**

- `ArgumentOutOfRangeException`: `count` is negative.

### AreCompatible

```csharp
public bool AreCompatible(SystemId first, SystemId second)
```

Whether two systems may be in flight at the same time.

**Parameters**

- `first`
- `second`

### ComputeSystemConflicts

```csharp
public IReadOnlyList<SystemConflict> ComputeSystemConflicts()
```

Computes the conflict graph over every registered system: systems no conflict joins may run concurrently. Allocates; for when the schedule is built, not every frame.

### UseImported

```csharp
public void UseImported(string path, string artifact, ImportSettings settings)
```

Says the image at `path` has been imported into `artifact` with `settings`: every load of the path reads the import, and an image already loaded from it is the import from now on, under the id it has, every material drawn with it drawing the import. A source still being read is waited for.

**Parameters**

- `path`: The image, by its path under the asset root.
- `artifact`: The import, its whole path.
- `settings`: The settings it was imported with, which say how it is sampled too.

**Exceptions**

- `AbyssException`: The import cannot be read; the path goes on reading its source.

### UseImageSettings

```csharp
public void UseImageSettings(string path, ImportSettings settings)
```

Says how the project's image at `path` is read, as its import settings say: every load of it from its source from now on reads it so, whoever asks for it - a sprite a scene names, a frame of a clip, a material file's slot - with its own filter and wrap and its colors read as it says. What a game played from its folders tells its world of each image before anything is loaded: an image read from its source already keeps how it was read.

**Parameters**

- `path`: The image, by its path under the asset root.
- `settings`: Its import settings; [`ImportSettings.NothingSaid`](abyss.core.importsettings.md#nothingsaid) forgets what was said.

**Exceptions**

- `AbyssException`: The path leaves the asset root, or the settings name what this build does not.

### UseTimeSettings

```csharp
public void UseTimeSettings(TimeSettings settings)
```

Gives the game's clock a game's Time settings: its fixed timestep, its largest frame and its time scale. What the editor tells the world as Project Settings changes them and at every Play, and a game as it starts.

**Parameters**

- `settings`

**Exceptions**

- `ArgumentException`: A number is one no clock can be given ([`TimeSettings.WhyNot`](abyss.core.timesettings.md#whynot)).

### Tween\<T\>

```csharp
public TweenId Tween<T>(ulong entity, Field<T> field, T to, float seconds, Ease ease = OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null) where T : unmanaged
```

Starts a tween of `field` on `entity`: from where it is once `delay` is over, or from `from`, to `to`, over `seconds`, by `ease`.

**Type parameters**

- `T`

**Parameters**

- `entity`: The entity whose field it moves.
- `field`: The field, as `Fields` names it.
- `to`: Where it goes.
- `seconds`: How long one way takes; 0 goes there at once.
- `ease`: How it eases.
- `delay`: How long it waits before it starts, in seconds.
- `loops`: How many times it goes, each way of a ping-pong one; [`Loops.Forever`](abyss.core.loops.md#forever) on and on.
- `pingPong`: Whether every other time it goes back, from where it went to where it came from.
- `unscaled`: Whether it moves by the real clock, on while the game is paused or slowed.
- `from`: Where it starts; null for where the field is once its delay is over.

**Exceptions**

- `ArgumentOutOfRangeException`: The seconds or the delay are less than 0 or not numbers, or the loops less than 0.
- `AbyssException`: The entity is gone, does not carry the field's component, or is in a world made without assets.

A tween is data on the entity, which goes with it; it moves after the clips, and after a UI document's style sheets, so it holds the field while it runs, and what it wrote stays once it ends. A new tween of the same field takes the place of the one running, from where that one left it; the same tween asked for again, as a game asking every frame does, goes on as it was, so asking again changes nothing and makes nothing.

Not from a system, whose frame may be running: there, [`CommandBuffer.Tween`](abyss.core.commandbuffer.md#tweent-1). A flow waits for one with [`GameCode.Tween`](abyss.core.gamecode.md#tweent-1).

```csharp
world.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f, ease: Ease.OutCubic);
world.Tween(coin, Fields.Sprite.Color, to: new Vector4(1, 1, 1, 0), seconds: 0.3f);
```

### StateOf

```csharp
public TweenState StateOf(TweenId tween)
```

How a tween is getting on, or how it ended.

**Parameters**

- `tween`: The tween, as [`World.Tween`](abyss.core.world.md#tweent-1) gave it.

### StopTween

```csharp
public bool StopTween(TweenId tween)
```

Stops a tween where it is, which it leaves its field at; whether it was running.

**Parameters**

- `tween`: The tween, as [`World.Tween`](abyss.core.world.md#tweent-1) gave it.

### CompleteTween

```csharp
public bool CompleteTween(TweenId tween)
```

Ends a tween at once where it goes, its field put there; whether it was running.

**Parameters**

- `tween`: The tween, as [`World.Tween`](abyss.core.world.md#tweent-1) gave it.

### StopTweens

```csharp
public int StopTweens(ulong entity)
```

Stops every tween of an entity where each is; how many there were.

**Parameters**

- `entity`: The entity.

### SetSceneDraft

```csharp
public int SetSceneDraft(SceneId scene, bool draft)
```

Makes `scene` a UI document being edited, everything in it a draft that every query leaves out and whatever is put in it after, or a scene again.

**Parameters**

- `scene`
- `draft`

**Returns** How many entities are in the scene.

**Exceptions**

- `AbyssException`: The entity is not a scene.

### ShowUiCanvasIn

```csharp
public void ShowUiCanvasIn(SceneId scene, uint texture, uint width, uint height, Vector2 screen)
```

Draws the draft scene `scene` on the canvas: into paint texture `texture`, `width` by `height` physical pixels, laid out as a screen `screen` pixels big at the scale the project's reference resolution gives it, whatever the game's own documents are drawn at. Its camera is made the first time, on a render layer nothing else is on.

**Parameters**

- `scene`
- `texture`
- `width`
- `height`
- `screen`

**Exceptions**

- `AbyssException`: Rendering is not enabled, the scene is not a draft, or the picture or the screen has no size.

Saying the same again changes nothing, so a caller can say it at every frame.

### HideUiCanvas

```csharp
public void HideUiCanvas()
```

Stops drawing the canvas, its copy taken away. Nothing, if it was never shown.

### PickInUiCanvas

```csharp
public ulong[] PickInUiCanvas(Vector2 at)
```

The elements of the draft drawn under `at`, a point of the canvas's picture as a share of its width and its height, zero to one from its top left: the one on top first, then each drawn beneath it. None where nothing is drawn.

**Parameters**

- `at`

### UiCanvasCorners

```csharp
public Vector2[]? UiCanvasCorners(ulong element)
```

Where the element of the draft `element` is drawn on the canvas: its corners as shares of the picture's width and height, from the top left round clockwise; null where it is not drawn.

**Parameters**

- `element`

**Exceptions**

- `AbyssException`: The bits are no entity's.

### UiCanvasRules

```csharp
public IReadOnlyList<UiRule> UiCanvasRules(ulong element)
```

Each field of the element of the draft `element` a stylesheet's rule sets as it is drawn on the canvas, with the rule that sets it; none where it is not drawn.

**Parameters**

- `element`

**Exceptions**

- `AbyssException`: The bits are no entity's.

### UiCanvasMatched

```csharp
public IReadOnlyList<UiMatch> UiCanvasMatched()
```

Every rule of the document's sheets applying to an element drawn on the canvas, as bevy\_flair applies it now - the states held there with the rest - with the elements of the draft it applies to; none while the canvas is hidden. A rule that sets nothing applies to nothing.

### UiCanvasNamed

```csharp
public UiNamed? UiCanvasNamed(ulong element)
```

What a selector can name the element of the draft `element` by as it is drawn on the canvas: its kind, its name and its classes; null where it is not drawn.

**Parameters**

- `element`

**Exceptions**

- `AbyssException`: The bits are no entity's.

### HoldInUiCanvas

```csharp
public void HoldInUiCanvas(ulong element, UiStates states)
```

Holds the element of the draft `element` in `states` on the canvas, so what its sheets say for each is what it is drawn by with nothing pointing at it; or lets it go, with none. Each copy made of it after is held so too.

**Parameters**

- `element`
- `states`

**Exceptions**

- `AbyssException`: The bits are no entity's.

### UiCanvasLaidOut

```csharp
public UiCanvasLaid? UiCanvasLaidOut(ulong element)
```

How the element of the draft `element` is laid out on the canvas, in the document's own pixels; null where it is not drawn.

**Parameters**

- `element`

**Exceptions**

- `AbyssException`: The bits are no entity's.

### UseUiSettings

```csharp
public void UseUiSettings(UiSettings settings)
```

Styles every document by the game's theme and lays them out for its reference resolution: what the editor tells the world as Project Settings changes them, and a game as it starts.

**Parameters**

- `settings`

**Exceptions**

- `AbyssException`: The engine cannot read the theme's name, saying why; it keeps the one it had.

### SetVolumetricFog

```csharp
public void SetVolumetricFog(ulong camera, CameraVolumetricFog? fog)
```

Gives a 3D camera of the game's volumetric fog as `fog` says, or takes it off for null. Writes nothing where it has that fog already, so it may be asked every frame. A game built for WebGL2 draws none.

**Parameters**

- `camera`
- `fog`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidFog` for an entity that is no 3D camera, or a fog with a step count of 0 or past [`CameraVolumetricFog.MostSteps`](abyss.core.cameravolumetricfog.md#moststeps), an ambient intensity or jitter below 0, or a number that is not one.

### VolumetricFogOf

```csharp
public CameraVolumetricFog? VolumetricFogOf(ulong camera)
```

A 3D camera's volumetric fog; null where it has none.

**Parameters**

- `camera`

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidFog` for an entity that is no 3D camera.

### SetFogVolume

```csharp
public void SetFogVolume(ulong entity, FogVolume? volume)
```

Makes an entity a box of fog as `volume` says, or takes its fog away for null. Writes nothing where it is that fog already, so it may be asked every frame: fog thickening as a storm comes, or drifting as its texture's offset moves.

**Parameters**

- `entity`
- `volume`

**Exceptions**

- `AbyssException`: `AbyssStatus.EntityNotFound` for an entity that is not there, and `AbyssStatus.InvalidFog` for a density or light intensity below 0, an absorption or scattering outside 0 to 1, an asymmetry not between -1 and 1, a number that is not one, or a density texture that is no 3D texture [`World.LoadVolume`](abyss.core.world.md#loadvolume) gave.

### LoadVolume

```csharp
public ImageId LoadVolume(ImageAddress image)
```

Starts loading the 3D texture an image is imported as, by its key - `Addresses.Volumes.Smoke` - and returns the id it will be known by, for a [`FogVolume`](abyss.core.fogvolume.md)'s density: its own, apart from the flat image the same file is.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadVolume

```csharp
public ImageId LoadVolume(string path)
```

Starts loading the 3D texture the image at `path` is imported as and returns the id it will be known by. Only its import is read, the editor's or a pack's, and nothing is in it until one is in hand, or where the image is imported flat.

**Parameters**

- `path`: Relative to the asset root.

**Exceptions**

- `AbyssException`: Assets are not enabled, or the path would escape the asset root.

### FogVolumeOf

```csharp
public FogVolume? FogVolumeOf(ulong entity)
```

An entity's box of fog; null where it is none.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: `AbyssStatus.EntityNotFound` for an entity that is not there.

### SpawnWindow

```csharp
public WindowId SpawnWindow(int x, int y, uint width, uint height, WindowFlags flags = None, uint background = 4278190080, string? title = null)
```

Opens a window beside the primary one, hidden.

**Parameters**

- `x`: Left edge of its client area, in physical pixels.
- `y`: Top edge of its client area, in physical pixels.
- `width`: Width of its client area, in physical pixels.
- `height`: Height of its client area, in physical pixels.
- `flags`: How it behaves.
- `background`: What it is cleared to when painting is enabled, packed as a [`PaintVertex`](abyss.core.paintvertex.md) color is: red in the lowest byte.
- `title`: What its title bar, the taskbar and Alt+Tab call it.

**Exceptions**

- `AbyssException`: For a window with no pixels in it.

### DespawnWindow

```csharp
public void DespawnWindow(WindowId window)
```

Closes a window opened with [`World.SpawnWindow`](abyss.core.world.md#spawnwindow), and everything drawing into it.

**Parameters**

- `window`

**Exceptions**

- `AbyssException`: For a window that is not one of those.

If the engine's camera was in it, the camera goes back to the primary window first; see [`World.SetCameraWindow`](abyss.core.world.md#setcamerawindow).

### PlaceWindow

```csharp
public void PlaceWindow(WindowId window, int x, int y)
```

Moves a secondary window's top left corner, in physical pixels.

**Parameters**

- `window`
- `x`
- `y`

Cheap to call every frame: saying where a window already is changes nothing.

### ResizeWindow

```csharp
public void ResizeWindow(WindowId window, uint width, uint height)
```

Sizes a secondary window's client area, in physical pixels.

**Parameters**

- `window`
- `width`
- `height`

### ShowWindow

```csharp
public void ShowWindow(WindowId window)
```

Shows a secondary window, which opens hidden.

**Parameters**

- `window`

### FocusWindow

```csharp
public void FocusWindow(WindowId window)
```

Gives a secondary window the keyboard.

**Parameters**

- `window`

### RetitleWindow

```csharp
public bool RetitleWindow(WindowId window, string title)
```

Changes what a window is called: the title bar, the taskbar and Alt+Tab.

**Parameters**

- `window`
- `title`

The main window's too. The same title again changes nothing, so it can be said every frame. False, not an exception, where there is no such window, as [`World.SetCursor`](abyss.core.world.md#setcursor): the main window does not exist before the first frame.

### HoldWindowClose

```csharp
public void HoldWindowClose(bool held)
```

Says whether the platform's request to close the main window is the caller's to answer.

**Parameters**

- `held`

Not held, the main window closes when the platform asks (its close button, Alt+F4), and the application with it. Held, it stays, and the request is reported once by [`World.WindowStateOf`](abyss.core.world.md#windowstateof) as [`WindowState.CloseRequested`](abyss.core.windowstate.md#closerequested): an editor with unsaved work asks, then quits or not. It may be said before the main window exists.

### WindowStateOf

```csharp
public WindowState? WindowStateOf(WindowId window)
```

What a window is doing, or null if there is no such window.

**Parameters**

- `window`

Null, not an exception, as the primary does not exist before the first frame or in a world with no windowing, and a caller asking every frame should not have to catch. [`WindowStateFlags.CloseRequested`](abyss.core.windowstateflags.md) is reported once and then forgotten.

### SetCursor

```csharp
public bool SetCursor(WindowId window, CursorShape shape)
```

Sets the shape the pointer takes over a window.

**Parameters**

- `window`
- `shape`

Each window keeps its own and the platform shows the one under the pointer, so an interface spread over several windows tells each the same shape. The same shape again changes nothing, so it can be said every frame. False, not an exception, where there is no such window, as [`World.WindowStateOf`](abyss.core.world.md#windowstateof) returns null.

### SetInputMethod

```csharp
public bool SetInputMethod(WindowId? window, Vector2 caret = default)
```

Turns the platform's input method on in a window for a text field the caller draws, or off.

**Parameters**

- `window`
- `caret`

An input method is how Japanese, Chinese and Korean are typed: it composes what is typed until it commits it. With it on, what it composes is the caller's to show at its caret ([`World.CompositionOf`](abyss.core.world.md#compositionof)), and what it commits is typed ([`World.ReadWindowText`](abyss.core.world.md#readwindowtext), [`World.ReadText`](abyss.core.world.md#readtext)); with it off, keys type as they are. What it offers is listed under `caret`, in the window's logical pixels from its top left.

On in one window, it is off in every other; null turns it off. A text field in a UI document turns it on for itself. False, not an exception, where there is no such window.

### CompositionOf

```csharp
public InputComposition? CompositionOf(WindowId window)
```

What an input method is composing in a window, or null while it composes nothing there or there is no such window.

**Parameters**

- `window`

As the last [`World.ReadWindowText`](abyss.core.world.md#readwindowtext) left it, which reads what the method did.

### CursorOf

```csharp
public CursorShape? CursorOf(WindowId window)
```

The shape the pointer takes over a window, or null if there is no such window.

**Parameters**

- `window`

### CaptureCursor

```csharp
public bool CaptureCursor(WindowId window, bool captured)
```

Hides the pointer over a window and holds it there, or lets go of it where it was taken.

**Parameters**

- `window`
- `captured`

For a camera the mouse turns. The motion still arrives, in [`InputState.MotionX`](abyss.core.inputstate.md#motionx) and [`InputState.MotionY`](abyss.core.inputstate.md#motiony). Held only while the window has focus, and inside it. Where the platform cannot hold the pointer still (X11) it is kept inside the window. Saying what is already so changes nothing: held twice, the pointer goes back to where it was taken first. False, not an exception, where there is no such window.

### ShowCursor

```csharp
public bool ShowCursor(WindowId window, bool shown)
```

Shows or hides the pointer over one of the engine's windows, held or not: what the editor does for a game that hides it, while the pointer is over the game's picture.

**Parameters**

- `window`
- `shown`

**Returns** `false` if there is no such window.

A pointer [`World.CaptureCursor`](abyss.core.world.md#capturecursor) holds stays hidden until it is let go. Saying what is already so changes nothing.

### IsCursorCaptured

```csharp
public bool? IsCursorCaptured(WindowId window)
```

Whether the pointer over a window is held, or null if there is no such window; see [`World.CaptureCursor`](abyss.core.world.md#capturecursor).

**Parameters**

- `window`

### HandleOf

```csharp
public (WindowHandleKind Kind, ulong Handle)? HandleOf(WindowId window)
```

The operating system's handle for a secondary window, or null until the platform has made it.

**Parameters**

- `window`

See [`World.WindowHandle`](abyss.core.world.md#windowhandle) for the primary's.

### Monitors

```csharp
public DisplayMonitor[] Monitors()
```

The monitors the platform reported, the primary first. Empty on a headless world.

### PaintWindow

```csharp
public uint PaintWindow(WindowId window, ReadOnlySpan<PaintVertex> vertices, ReadOnlySpan<uint> indices, ReadOnlySpan<PaintBatch> batches, float width, float height)
```

Draws one frame of triangles into a secondary window, laid out across `width` by `height`.

**Parameters**

- `window`
- `vertices`
- `indices`
- `batches`
- `width`
- `height`

**Returns** How many triangles reached a mesh.

**The size is the caller's, not the window's:** the frame's width and height meet the window's edges, so an interface laid out in logical units fills a window known in physical ones. See [`Paint`](abyss.core.world.md#paint) for the rest.

### SetCameraWindow

```csharp
public void SetCameraWindow(WindowId window)
```

Moves the engine's camera into a window.

**Parameters**

- `window`

Where in it is [`World.SetCameraViewport`](abyss.core.world.md#setcameraviewport)'s, in that window's physical pixels. The same window again changes nothing, so it can be said every frame. The interface in the window left starts clearing it, and the one in the window arrived in stops, as clearing would erase the scene.

### SetCameraActive

```csharp
public void SetCameraActive(bool active)
```

Switches the engine's camera on or off.

**Parameters**

- `active`

Off, the scene is not drawn (Bevy does not hand the camera to the renderer) and every window's interface clears what is under it; where it points and its rectangle are kept. For a Scene panel closed or behind another tab. The same again changes nothing.

### ShowGameIn

```csharp
public void ShowGameIn(uint texture, uint width, uint height, float scale)
```

Draws the game's own cameras into a texture instead of a window, for an editor's Game view, which paints the texture like any other.

**Parameters**

- `texture`: The paint texture id to draw into, as [`SetPaintTexture`](abyss.core.world.md#setpainttexture) names one.
- `width`: Its width in physical pixels.
- `height`: Its height in physical pixels.
- `scale`: Physical pixels per logical pixel, as in the window it is shown in.

**Exceptions**

- `AbyssException`: Rendering is not enabled, or the size or scale is zero.

From the next frame every camera except the engine's own (the Scene view's) draws there, whether a scene brought it or the game spawned it. Only the render target changes, and a scene does not save it: viewport, order and active state stay the game's. The same size again changes nothing; a new size keeps the texture id.

### TakeScreenshot

```csharp
public uint TakeScreenshot(uint width, uint height, uint supersample, string? path, bool copy)
```

Requests a screenshot of the game as the Game view draws it: `width` by `height` pixels (the view's own size and scale when either is zero), rendered `supersample` times larger each way and scaled down; saved as a PNG at `path` if given, creating its folder, and copied to the clipboard if `copy`. Editor only: a game's executable is built without it.

**Parameters**

- `width`
- `height`
- `supersample`
- `path`
- `copy`

**Returns** The number [`World.FinishedScreenshot`](abyss.core.world.md#finishedscreenshot) reports it by.

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidScreenshot`, with the reason, when it cannot be taken: no Game view, no game camera drawing, a supersample outside 1 to 4, nowhere to save it, or a picture larger than the GPU can draw.

It is taken a few frames later, at its own size once the game's interface is laid out for it, and saved on its own thread; [`World.FinishedScreenshot`](abyss.core.world.md#finishedscreenshot) reports when.

### FinishedScreenshot

```csharp
public (uint Id, bool Kept)? FinishedScreenshot()
```

The oldest screenshot taken since this was last asked - its number and whether it was saved and copied as asked, the log saying why not - or null where none has been.

### StartRecording

```csharp
public uint StartRecording(string path, uint fps, RecordingQuality quality, bool steady, bool sound, bool cursor)
```

Starts recording a video of the game as the Game view draws it, to the MP4 at `path`, creating its folder, or a WebM beside it on a Linux without an MP4 encoder ([`World.FinishedRecording`](abyss.core.world.md#finishedrecording)): `fps` frames a second at `quality`, with the game clock stepped one frame at a time when `steady` (smooth however long a frame takes) or read as it plays otherwise, the game's sound included when `sound`, and the mouse cursor drawn in where it is over the Game view, as the system shows it, when `cursor`. Editor only: a game's executable is built without it.

**Parameters**

- `path`
- `fps`
- `quality`
- `steady`
- `sound`
- `cursor`

**Returns** The number [`World.FinishedRecording`](abyss.core.world.md#finishedrecording) reports it by.

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidRecording`, with the reason, when it cannot record: a recording is already running, there is no Game view, the rate is unsupported, there is nowhere to write, or the platform has no encoder.

The Game view's current size is used, so keep it until [`World.StopRecording`](abyss.core.world.md#stoprecording); [`World.FinishedRecording`](abyss.core.world.md#finishedrecording) reports when the file is written.

### StopRecording

```csharp
public void StopRecording()
```

Stops the video being recorded, which is written once its last pictures are in. Nothing where none is.

### Recording

```csharp
public (RecordingState State, double Seconds) Recording()
```

Whether a video is being recorded, and how many seconds of it have been kept.

### FinishedRecording

```csharp
public (uint Id, ulong Pictures, bool Written, string Path)? FinishedRecording()
```

The oldest video finished since this was last asked - its number, how many pictures it holds, whether it was written, the log saying why not, and where - or null where none has been.

Its path is the one [`World.StartRecording`](abyss.core.world.md#startrecording) was given, or on Linux the same with `.webm` in place of its extension where the system has no MP4 encoder.

### ShowPreviewIn

```csharp
public void ShowPreviewIn(EditorPreview preview, uint texture, uint width, uint height, float scale)
```

Has the camera of `preview` draw into paint texture `texture`: an editor's picture of one model, with a camera and a light of its own on a render layer nothing else is on, made the first time. See [`World.AdoptPreview`](abyss.core.world.md#adoptpreview).

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.
- `texture`: The paint texture id to draw into, as [`SetPaintTexture`](abyss.core.world.md#setpainttexture) names one.
- `width`: Its width in physical pixels.
- `height`: Its height in physical pixels.
- `scale`: Physical pixels to a logical one, as the window it is shown in has it.

**Exceptions**

- `AbyssException`: Rendering is not enabled, or the size or scale is nothing.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

Saying the same size again changes nothing, so a caller can say it at every frame.

### HidePreview

```csharp
public void HidePreview(EditorPreview preview)
```

Stops the camera of `preview` drawing, while nothing shows it. Nothing, if it was never shown.

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### AdoptPreview

```csharp
public void AdoptPreview(EditorPreview preview, ulong root)
```

Makes `root` and everything under it the model `preview` shows, or none for zero. It becomes the engine's (not listed in the hierarchy, not kept by Play's snapshot, left alone by the Game view) and goes on that preview's render layer, so only its camera draws it and the Scene view does not pick it. The camera frames it once its meshes are there.

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.
- `root`: The model's root: an instance of its prefab in no scene; zero for none.

**Exceptions**

- `AbyssException`: The entity is not there.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### OrbitPreview

```csharp
public void OrbitPreview(EditorPreview preview, float yaw, float pitch, float zoom)
```

Turns the camera of `preview` round its model: `yaw` degrees round from in front, `pitch` degrees above it, and `zoom` times as far as it takes to see all of it.

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.
- `yaw`: Degrees round, from in front, towards its right.
- `pitch`: Degrees above it; from -89 to 89.
- `zoom`: How far, from 0.2 to 5 times as far as it takes to see it all.

**Exceptions**

- `AbyssException`: A number outside those.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### LightPreview

```csharp
public void LightPreview(EditorPreview preview, bool on)
```

Switches the light of `preview` on or off. A preview stands in a studio, a gray room with soft lights that a metal reflects; with its light off, the studio alone lights what it shows.

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.
- `on`: Whether the light is on, as it starts.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### ReframePreview

```csharp
public void ReframePreview(EditorPreview preview)
```

Frames the model of `preview` afresh, from its meshes' bounds as they are now, as it is framed when it is first shown: after it has changed size under the camera, say.

**Parameters**

- `preview`: Which preview: the Inspector's, or the Package Manager's.

**Exceptions**

- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### TakeThumbnail

```csharp
public void TakeThumbnail(ulong root, string file)
```

Asks for a picture of `root`, and what is under it, to be drawn and written to the PNG `file`, its folder made: a material's thumbnail, of the sphere the editor drew it on. It is drawn once those asked for before it are done, apart from every scene, and is the engine's from now on; [`World.FinishedThumbnail`](abyss.core.world.md#finishedthumbnail) says when it is done, after which the caller despawns it.

**Parameters**

- `root`: The entity to draw, with what is under it.
- `file`: Where its picture goes, its whole path.

**Exceptions**

- `AbyssException`: The world does not render (`AbyssStatus.NoRenderer`), the entity is not there, or in a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### FinishedThumbnail

```csharp
public (ulong Root, bool Written)? FinishedThumbnail()
```

The oldest thumbnail done with since this was last asked - the entity it was drawn of and whether its picture was written, the log saying why not - or null where none has been.

### GameCameras

```csharp
public int GameCameras()
```

How many of the game's own cameras are drawing: active, and not the engine's. Zero in a world that does not render; a Game view warns at zero.

### UnseenSprites

```csharp
public int UnseenSprites()
```

How many of the game's sprites none of its cameras draws: all shown ones where no 2D camera of the game's draws, as only a 2D camera draws a sprite; else none. Zero in a world that does not render.

### SetWindowIcon

```csharp
public bool SetWindowIcon(string path)
```

Puts a PNG icon on the window, which is not the executable's icon a file browser shows. False before the window exists, the first frame, so a frame loop asks again next frame.

**Parameters**

- `path`: The PNG to read.

**Returns** Whether the window existed and took it.

**Exceptions**

- `AbyssException`: If the file cannot be read or decoded.

### SetWindowIconFromExecutable

```csharp
public bool SetWindowIconFromExecutable()
```

Puts the executable's own icon on the window - the one a build writes into a built game - at the title bar's size and the taskbar's. Returns whether it was set: false before the window exists, so it is asked again on a later frame; elsewhere than Windows there is nothing to set, and it is true.

**Exceptions**

- `AbyssException`: The executable carries no icon.

### Create

```csharp
public static World Create(WorldSetup? setup = null)
```

Creates a world with what `setup` names, then adds the game's plugins.

**Parameters**

- `setup`: Its window, assets and renderer, or `null` for none: a headless world. See [`WorldSetup`](abyss.core.worldsetup.md) for why they are given here and not later.

**Exceptions**

- `ArgumentException`: The window has no title or no size.
- `AbyssException`: The native core refused to create the world: a GPU renderer without a window (`AbyssStatus.NoWindow`), or a window requested off the main thread.
- `InvalidOperationException`: The native library's ABI does not match; or, on Windows, a window is requested on a multithreaded-apartment thread, because the game's Main is not marked `[STAThread]`.

### RegisterComponent\<T\>

```csharp
public ComponentType<T> RegisterComponent<T>(string? name = null) where T : unmanaged
```

Registers `T` as a component type, its size and alignment from the CLR layout.

**Type parameters**

- `T`: A plain-data struct, `[StructLayout(LayoutKind.Sequential)]`: the native side never runs a destructor, so a component owning memory or a handle would leak it.

**Parameters**

- `name`: Display name; defaults to the type name.

### RegisterAnimationEvent\<T\>

```csharp
public ComponentType<T> RegisterAnimationEvent<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string? name = null) where T : unmanaged
```

Registers an animation event's struct: as a component nothing carries, so its fields are described and shown as a component's are, and listed among the world's [`World.AnimationEvents`](abyss.core.world.md#animationevents) rather than its [`World.AddableComponents`](abyss.core.world.md#addablecomponents). What the generator behind [`AnimationEventAttribute`](abyss.core.animationeventattribute.md) calls.

**Type parameters**

- `T`: The struct.

**Parameters**

- `fields`: Where its fields are, measured.
- `hints`: What its fields' attributes say of showing them.
- `name`: The name clips' events name it by; the type's own name for null.

**Returns** The struct, as a component of this world.

### AnimationEventTypes

```csharp
public IReadOnlyList<AnimationEventType> AnimationEventTypes()
```

Each animation event registered, described for an editor: its fields as its layout has them, what its hints say of showing them, and the bytes it starts as, in the order of its name.

### Component\<T\>

```csharp
public ComponentType<T> Component<T>() where T : unmanaged
```

The component `T`, as this world first registered it: for what needs one it did not register, a game's plugin above all, since registering again declares a second component. The engine's own are asked for by name: [`World.Transform`](abyss.core.world.md#transform) and the rest.

**Type parameters**

- `T`: A component declared from C\#.

**Exceptions**

- `InvalidOperationException`: Nothing has registered it in this world.

### RegisterComponent\<T\>

```csharp
public ComponentType<T> RegisterComponent<T>(ReadOnlySpan<ComponentFieldSpec> fields, string? name = null) where T : unmanaged
```

Registers a component with a table of where its fields are, so it is inspected as the engine's are. The table is copied, and refused where a field runs past the component or two overlap. Prefer [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md), which writes the table from the fields' addresses.

**Type parameters**

- `T`: The plain-data struct to store. See [`World.RegisterComponent`](abyss.core.world.md#registercomponentt).

**Parameters**

- `fields`: Where the fields are. May be empty, which is the undescribed case.
- `name`: Display name; defaults to the type name.

**Exceptions**

- `AbyssException`: The table does not fit the component it describes.

### RegisterComponent\<T\>

```csharp
public ComponentType<T> RegisterComponent<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string? name = null) where T : unmanaged
```

Registers a component with its field table and how an inspector shows the fields: what [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md)'s generator calls, with [`RangeAttribute`](abyss.core.rangeattribute.md), [`TooltipAttribute`](abyss.core.tooltipattribute.md) and [`HideInInspectorAttribute`](abyss.core.hideininspectorattribute.md). The hints stay on this side ([`World.HintsOf`](abyss.core.world.md#hintsof)), checked first: one naming no field, or a range on no number, is refused.

**Type parameters**

- `T`: The plain-data struct to store. See [`World.RegisterComponent`](abyss.core.world.md#registercomponentt).

**Parameters**

- `fields`: Where the fields are. May be empty, which is the undescribed case.
- `hints`: How to show them. May be empty.
- `name`: Display name; defaults to the type name.

**Exceptions**

- `ArgumentException`: A hint does not fit the fields.
- `AbyssException`: The table does not fit the component it describes.

### RegisterComponent\<T\>

```csharp
public ComponentType<T> RegisterComponent<T>(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints, string? name, in T start) where T : unmanaged
```

Registers `T` with a field table, hints, and what a new value starts as: `start`, made by the struct's constructor, so its field initializers are what Add Component, a scene load and a spawn give it.

**Type parameters**

- `T`: The plain-data struct to store.

**Parameters**

- `fields`: Where the fields are.
- `hints`: How to show them.
- `name`: Display name; defaults to the type name.
- `start`: A new value of it, as it starts.

**Exceptions**

- `ArgumentException`: A hint does not fit the fields.
- `AbyssException`: The table does not fit the component it describes.

### SetComponentStart\<T\>

```csharp
public void SetComponentStart<T>(ComponentType<T> type, in T start) where T : unmanaged
```

Says what a new value of a component declared from C\# starts as: `start`, from then on; all zero is the same as saying nothing. See [`RegisterComponent<T>`](abyss.core.world.md#registercomponentt-3).

**Type parameters**

- `T`

**Parameters**

- `type`
- `start`

**Exceptions**

- `AbyssException`: The component is the engine's, whose start its own type makes.

### CurveFields

```csharp
public IReadOnlyList<string> CurveFields()
```

The fields a clip's curve can write, each `Component.Field`: every number and flag of a component declared from C\# with a field table - the newest registration of each name, an animation event's struct and a project's settings left out - in the order of their names. A turn ([`FieldHint.Turn`](abyss.core.fieldhint.md#turn)) is its X, Y and Z, its angles in degrees, and never its W: a number of a quaternion keyed alone is no turn. See [`World.CurveTurns`](abyss.core.world.md#curveturns).

### CurveTurns

```csharp
public IReadOnlyList<string> CurveTurns()
```

The game's turns a clip's curves key, each `Component.Field` ([`FieldHint.Turn`](abyss.core.fieldhint.md#turn)): every Quaternion field of a component [`World.CurveFields`](abyss.core.world.md#curvefields) lists, keyed by its X, Y and Z there, its angles in degrees, or by orientations naming it; in the order of their names.

### HintsOf

```csharp
public IReadOnlyList<FieldHint> HintsOf(ComponentId component)
```

What a component's author said about its fields, how they are shown and what they were called before: C\# attributes on one declared here, Bevy custom attributes on a Rust one (`#[reflect(@Range(0.0, 1.0))]`); empty for one that said nothing. See [`FieldHint`](abyss.core.fieldhint.md).

**Parameters**

- `component`: Which component.

**Exceptions**

- `AbyssException`: The id names no component.

### EngineComponent\<T\>

```csharp
public ComponentType<T> EngineComponent<T>(string name) where T : unmanaged
```

Binds a component the engine declares in Rust, checking this side's mirror has its size and alignment. Not enough for a `#[repr(Rust)]` type of Bevy's, which the compiler reorders: its caller checks the offsets too, as [`World.Transform`](abyss.core.world.md#transform) does against [`World.LayoutOf`](abyss.core.world.md#layoutof-3).

**Type parameters**

- `T`: The mirror struct. Must match the engine's layout exactly.

**Parameters**

- `name`: The name the engine registered it under.

**Exceptions**

- `InvalidOperationException`: The mirror does not match.

### LayoutOf

```csharp
public ComponentLayout LayoutOf(string name)
```

Finds a component by name and reads where its fields sit, as the Rust compiler laid them out: any component, the engine's, one declared from C\#, or any Bevy's type registry knows (`#[reflect(Component)]`). Read and write the values with [`Chunk.GetFieldView`](abyss.core.chunk.md#getfieldviewt); a mirror ([`World.EngineComponent`](abyss.core.world.md#enginecomponentt)) is faster where there is one. A component with nothing describable in it, such as a Rust enum, has no fields.

**Parameters**

- `name`: The component's name: the engine's, a declared one, Bevy's short name, or the full Rust type path where two types share a short one.

**Exceptions**

- `AbyssException`: `AbyssStatus.ComponentNotFound` when nothing answers to the name.

### RenderEntities

```csharp
public (ulong Camera, ulong Light)? RenderEntities()
```

The camera and light the renderer spawned, or `null` if rendering is not enabled: ordinary entities, moved by writing their [`World.Transform`](abyss.core.world.md#transform).

### VisibleCount

```csharp
public uint VisibleCount()
```

How many entities the renderer drew on the last frame: those Bevy's `ViewVisibility` marks as passing culling for some view, a shadow-casting light's included.

### WindowSize

```csharp
public (float Width, float Height, float Scale)? WindowSize()
```

How big the window is in logical pixels, which layout and the cursor use, and how many physical pixels one of those is, which a font atlas is built at; null until the window exists, after the first frame.

### Transform

```csharp
public ComponentType<Transform> Transform()
```

The local transform, Bevy's `Transform`, bound to this world, its mirror's offsets checked against the Rust compiler's on first call, as the type is `#[repr(Rust)]`. A spawned transform is zeroed, not the identity.

**Exceptions**

- `InvalidOperationException`: The managed mirror and the engine disagree about where a field is: a build to stop, as reading through the mirror would misread every entity.

### GlobalTransform

```csharp
public ComponentType<GlobalTransform> GlobalTransform()
```

The world-space transform, Bevy's `GlobalTransform`, an affine matrix, bound to this world and checked as [`World.Transform`](abyss.core.world.md#transform) is. Written by Bevy's propagation in [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe): read it, do not write it.

### Spawn

```csharp
public void Spawn(int count, params ReadOnlySpan<ComponentId> components)
```

Spawns `count` zero-initialized entities, each carrying every listed component; fill them through the chunk spans afterwards.

**Parameters**

- `count`
- `components`

### CreateQuery

```csharp
public Query CreateQuery(params ReadOnlySpan<QueryTerm> terms)
```

Creates a query over the given terms. Column order follows term order.

**Parameters**

- `terms`

### CreateQuery

```csharp
public Query CreateQuery(ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters)
```

Creates a query over the given terms, narrowed by presence filters, which produce no columns but let two writers of a component be seen as disjoint ([`QueryFilter`](abyss.core.queryfilter.md)).

**Parameters**

- `terms`
- `filters`

### CreateArchetype

```csharp
public Archetype CreateArchetype(params ReadOnlySpan<ComponentId> components)
```

Registers a component set entities can be created with, given, or stripped of at runtime, validated once here rather than on every command.

**Parameters**

- `components`

### CreateCommandBuffer

```csharp
public CommandBuffer CreateCommandBuffer()
```

Creates a command buffer that records against this world, unrestricted: a system's own is held to what it declared.

### Apply

```csharp
public CommandOutcome Apply(CommandBuffer commands)
```

Applies a command buffer recorded outside a schedule, for setup code and tests; a system's is applied by the schedule.

**Parameters**

- `commands`

### Tick

```csharp
public void Tick()
```

Advances the world's change tick, delimiting one frame.

### RunBevyFrame

```csharp
public bool RunBevyFrame()
```

Runs one frame of Bevy's schedule, everything Bevy's plugins install; not the managed [`Schedule`](abyss.core.schedule.md), which a frame runs as well in the order the game wants. Every outstanding chunk is stale afterwards.

**Returns** `false` if a plugin, the renderer, is still starting up and no frame ran: try again next frame.

### WindowHandle

```csharp
public (WindowHandleKind Kind, ulong Handle)? WindowHandle()
```

The operating system's handle for this world's window, and which kind it is.

**Returns** The handle and its kind, or `null` until the loop has run a frame, when Bevy creates the window.

### RendererDescription

```csharp
public string RendererDescription()
```

Describes the GPU the renderer runs on, or an empty string until its device is built: whether it got the real GPU or fell back to software, which a cleared window cannot tell.

### SetClearColor

```csharp
public void SetClearColor(float r, float g, float b, float a = 1)
```

Changes the color the window is cleared to each frame: red, green, blue and alpha in sRGB, zero to one. The sky behind a scene; a camera's fog of the same color ([`World.SetFog`](abyss.core.world.md#setfog)) makes the two one.

**Parameters**

- `r`
- `g`
- `b`
- `a`

### RunFrameLoop

```csharp
public int RunFrameLoop(Func<float, bool> frame, Action<float>? fixedStep = null)
```

Hands the frame loop to Bevy, whose windowing takes the thread, and calls `frame` once a frame until it returns `true` or Bevy exits.

**Parameters**

- `frame`: The game's frame, given the real seconds since the previous one; the game's own (paused, scaled) are [`GameTime.DeltaTime`](abyss.core.gametime.md#deltatime) of [`World.Time`](abyss.core.world.md#time), read as the frame starts. Everything a per-frame loop would do goes here, such as [`Schedule.Run`](abyss.core.schedule.md#run) and applying commands. Return `true` to stop the loop.
- `fixedStep`: The game's fixed systems, if any ([`Schedule.RunFixed`](abyss.core.schedule.md#runfixed)): called once per step of the game's fixed clock, from Bevy's `FixedUpdate`, before that frame's `frame`, with the step. An exception from it stops the loop, as one from `frame` does.

**Returns** The process exit code Bevy chose; 0 for a clean exit.

It returns when the loop ends, and the world ends with it: Bevy's `App::run` never returns the app, so every later call fails with `AbyssStatus.AppExited` and only [`World.Dispose`](abyss.core.world.md#dispose) remains. An exception from `frame` ends the loop and is rethrown here, since it must not unwind into Rust; a panic in the engine ends it after that frame and is thrown as `AbyssStatus.Poisoned` with the panic message. In a browser it returns 0 as soon as the loop starts ([`World.LoopOnPage`](abyss.core.world.md#looponpage)), and a frame's exception is logged.

### RefreshVersion

```csharp
public void RefreshVersion()
```

Re-reads the structural version from the native core, after Rust changed the world other than through this class.

### Dispose

```csharp
public void Dispose()
```

Destroys the world. Every chunk pointer taken from it becomes dangling.

### RecordProfile

```csharp
public void RecordProfile(bool recording)
```

Starts recording the engine's side of each frame's time, what was kept before forgotten, or stops it. Nothing is timed until the frame loop runs.

**Parameters**

- `recording`

### ProfileFrame

```csharp
public ulong? ProfileFrame()
```

The number of the frame being timed, which [`TakeProfiledFrames`](abyss.core.world.md#takeprofiledframes) gives later; null while none is.

### TakeProfiledFrames

```csharp
public int TakeProfiledFrames(Span<ProfiledFrame> into)
```

Takes the frames timed and not taken yet, oldest first, as many as `into` holds.

**Parameters**

- `into`

**Returns** How many it took.

### TakeProfiledRenders

```csharp
public int TakeProfiledRenders(Span<ProfiledRender> into)
```

Takes the render thread's drawings timed and not taken yet, oldest first, as many as `into` holds.

**Parameters**

- `into`

**Returns** How many it took.

### ProfilePartName

```csharp
public string ProfilePartName(ProfilePart kind, int index)
```

What part `index` of a profile is called; empty for one past them.

**Parameters**

- `kind`
- `index`

### CreateScene

```csharp
public SceneId CreateScene()
```

Makes a scene with nothing in it, called `Untitled`, from no file.

### CreateScene

```csharp
public SceneId CreateScene(string name, string path)
```

Makes a scene with nothing in it.

**Parameters**

- `name`: What it is called: its file's name, as the hierarchy shows it.
- `path`: The file it is read from or will be written to; empty for none.

### SceneOf

```csharp
public SceneId SceneOf(ulong entity)
```

The scene an entity is in: [`SceneId.None`](abyss.core.sceneid.md#none) for one in none, and for one that has gone, since the caller did not choose when it died.

**Parameters**

- `entity`

### Scenes

```csharp
public SceneId[] Scenes()
```

Every scene there is, in the order they were made.

### EntitiesIn

```csharp
public ulong[] EntitiesIn(SceneId scene)
```

Everything in a scene, children included, in the order each joined it, or in tree order once [`World.SortSceneByTree`](abyss.core.world.md) has put it so.

**Parameters**

- `scene`

**Exceptions**

- `AbyssException`: The entity is not a scene.

### SceneName

```csharp
public string SceneName(SceneId scene)
```

What a scene is called: its file's name, or `Untitled` for one never saved.

**Parameters**

- `scene`

**Exceptions**

- `AbyssException`: The entity is not a scene.

### ScenePath

```csharp
public string ScenePath(SceneId scene)
```

The file a scene was read from or last written to; empty for one never saved.

**Parameters**

- `scene`

**Exceptions**

- `AbyssException`: The entity is not a scene.

### SceneSavedAs

```csharp
public void SceneSavedAs(SceneId scene, string name, string path)
```

Says a scene was written to `path`, and calls it `name` from now on.

**Parameters**

- `scene`
- `name`
- `path`

**Exceptions**

- `AbyssException`: The entity is not a scene.

### UnloadScene

```csharp
public int UnloadScene(SceneId scene)
```

Unloads a scene: despawns it, and with it everything in it, children included.

**Parameters**

- `scene`

**Returns** How many entities were in it.

**Exceptions**

- `AbyssException`: The entity is not a scene.

### IsSceneLoading

```csharp
public bool IsSceneLoading(SceneId scene)
```

Whether a scene is loading: everything in it left out of every query until it is shown.

**Parameters**

- `scene`

**Exceptions**

- `AbyssException`: The entity is not a scene.

[`SceneLoader`](abyss.core.scenes.sceneloader.md) loads a scene this way, a slice at a time, and shows it all at once when it is built; see [`World.SetSceneLoading`](abyss.core.world.md#setsceneloading).

### SetSceneLoading

```csharp
public int SetSceneLoading(SceneId scene, bool loading)
```

Switches a scene to loading, or shows it: everything in it at once.

**Parameters**

- `scene`
- `loading`

**Returns** How many entities are in the scene.

**Exceptions**

- `AbyssException`: The entity is not a scene.

While loading, everything in the scene is excluded from every query (the game's systems, Bevy's and the renderer's), as a disabled entity is, and so is anything added to it later by spawning, moving or parenting. Showing removes only the loader's marker, so what the scene disabled itself stays disabled. The loader ([`SceneLoader`](abyss.core.scenes.sceneloader.md)) calls it: it builds a scene in the loading state and shows it when built, and switches one back before despawning it in slices.

## Constants

### LinePoints

```csharp
public const string LinePoints = "points"
```

Where a Line keeps its points among its choices.

### MaxPlayers

```csharp
public const int MaxPlayers = 8
```

How many players a game can have.

### SplineKnots

```csharp
public const string SplineKnots = "knots"
```

Where a Spline keeps its knots among its choices.

### SplineSteps

```csharp
public const int SplineSteps = 16
```

How many straight pieces the Scene view picks each span of a spline's curve by.
