# Schedule

Class in `Abyss.Core`, from `Abyss.Core`.

An ordered set of systems that the engine can run, sequentially or in parallel.

```csharp
public sealed class Schedule : IDisposable
```

## Remarks

Systems that do not conflict may overlap; those that do are ordered by registration index, so a parallel run gives exactly the sequential result. Borrows are taken and released around each run. A system that throws is reported ([`Schedule.SystemFailed`](abyss.core.schedule.md#systemfailed)) and the rest run: one bad script does not freeze the game, and neither path skips systems.

## Constructors

### Schedule

```csharp
public Schedule(World world)
```

Creates an empty schedule over `world`.

**Parameters**

- `world`

## Properties

### Stopping

```csharp
public CancellationToken Stopping { get; }
```

Canceled when this schedule's game stops: Stop in the editor, quitting, the game's scripts built again.

### Timings

```csharp
public ISystemTimings? Timings { get; set; }
```

What is told how long each system took as it ran and what it allocated, for a profiler; nothing is measured while it is null, as it is unless something sets it. Its [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems are told to this schedule's.

### World

```csharp
public World World { get; }
```

The world this schedule runs against.

### Fixed

```csharp
public Schedule Fixed { get; }
```

The systems that run at the game's fixed rate rather than once a frame: a schedule of their own over the same world, run once for each step of the fixed clock with the step as their [`SystemContext.DeltaTime`](abyss.core.systemcontext.md#deltatime), a sixtieth of a second unless the project's Time settings say otherwise, before the frame's systems. For what must move the same at any frame rate: physics.

A system goes in with `schedule.Fixed.Add(...)` or [`AbyssSystemAttribute.Fixed`](abyss.core.abysssystemattribute.md#fixed), ordered among its own and never overlapping the frame's. Run by [`Schedule.RunFixed`](abyss.core.schedule.md#runfixed), after the [`Schedule.Input`](abyss.core.schedule.md#input) systems; held while paused.

### Input

```csharp
public Schedule Input { get; }
```

The systems that set the players' controls for each fixed step ([`GameNetwork.SetInput`](abyss.core.gamenetwork.md#setinputt)): a schedule of their own, run at the start of each step before the [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, which read what they set from the entities the player controls.

A system goes in with `schedule.Input.Add(...)` or [`AbyssSystemAttribute.Input`](abyss.core.abysssystemattribute.md#input). It reads the devices as a fixed system does, what happened since the step before; see [`NetInputAttribute`](abyss.core.netinputattribute.md).

### IsFixed

```csharp
public bool IsFixed { get; }
```

Whether this is a schedule's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) or [`Schedule.Input`](abyss.core.schedule.md#input) systems: what runs once a fixed step.

### IsInput

```csharp
public bool IsInput { get; }
```

Whether this is a schedule's [`Schedule.Input`](abyss.core.schedule.md#input) systems.

### Count

```csharp
public int Count { get; }
```

Number of systems in the schedule.

### Frame

```csharp
public long Frame { get; }
```

Frames run so far.

### DrawsGizmos

```csharp
public bool DrawsGizmos { get; set; }
```

Whether what its systems draw with their [`SystemContext.Gizmos`](abyss.core.systemcontext.md#gizmos) is kept, for the editor to draw over its Scene panel: set for the schedules the editor runs. Off, as it is in a game on its own, every call to draw returns at once and nothing is kept.

### CriticalPathLength

```csharp
public int CriticalPathLength { get; private set; }
```

The longest chain of systems that must run one after another: the fewest sequential steps a frame needs on any number of cores. Available after the plan is built.

### SystemFailed

```csharp
public SystemErrorHandler? SystemFailed { get; set; }
```

Called when a system throws. Set it to route failures into the host's logging.

Unset, failures go to [`Log`](abyss.core.log.md) as errors from `schedule`, the editor's Logs panel. Called under a lock, so it need not be thread-safe; an exception it throws propagates.

### FailureCount

```csharp
public long FailureCount { get; private set; }
```

Total system failures observed since the schedule was created.

## Methods

### WhenSpriteResizedInEditor\<T\>

```csharp
public Schedule WhenSpriteResizedInEditor<T>(SpriteResizedInEditor<T> follow) where T : unmanaged
```

Has the editor change a `T` on an entity as it resizes the entity's sprite - its Size changed by the Rect tool, typed in the Inspector, given back to the image's, or any of those undone - inside the same step of the undo: how a collider stays fitted to its sprite as the sprite is stretched. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`

**Parameters**

- `follow`

**Returns** This schedule, for chaining.

Told the size the sprite was drawn at and the size it is drawn at now, however it changed, so a drag told at every frame is followed a step at a time and an undo is the way back. One that throws is said in the logs, and the component left as it was.

### WhenAddedInEditor\<T\>

```csharp
public Schedule WhenAddedInEditor<T>(AddedInEditor<T> fill) where T : unmanaged
```

Has the editor fill a `T` it puts on an entity with Add Component (after its initializers, within the same undo step) from what the entity is: a collider fitting the sprite it is put on. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build): the component stays plain data, and what fits it is the plugin's.

**Type parameters**

- `T`

**Parameters**

- `fill`

**Returns** This schedule, for chaining.

Let go of with this schedule. A component loaded with a scene, spawned by code or added as a game plays is not filled: only what a person adds in the editor. One that throws is logged, and the component kept as it started.

### BakeInEditor

```csharp
public Schedule BakeInEditor(string name, string title, string version, MeshBaker bake)
```

Has the editor bake each mesh of every model ticked for `name` as the model is imported: `bake` run on the mesh's corners and triangles, in the background, and what it gives kept beside the import and packed with the model, which a game reads with [`World.Baked`](abyss.core.world.md#baked). The model's import settings have a tick, `title`, and [`World.WantBaked`](abyss.core.world.md#wantbaked) ticks it. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Parameters**

- `name`: What the tick is kept as in a model's sidecar, and what the bake is found by: lowercase letters, digits, dots, dashes and underscores, as a package's id is.
- `title`: What the tick is called in a model's import settings.
- `version`: What it bakes as: a change bakes every ticked model again, as Jolt's version does a Mesh Collider 3D's.
- `bake`: What it makes of one mesh, on a thread of its own.

**Returns** This schedule, for chaining.

**Exceptions**

- `ArgumentException`: The name is not one a file can be called by.

### ChoicesInEditor\<T\>

```csharp
public Schedule ChoicesInEditor<T>(string field, Func<World, IReadOnlyList<string>> names) where T : unmanaged
```

Has the Inspector show `field` - a whole number - of every `T` as a list of the names `names` gives, the field holding the place of the one picked, from 0: what a component names out of a list the project keeps, a navmesh surface's agent type out of the Navigation settings'. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`

**Parameters**

- `field`
- `names`

**Returns** This schedule, for chaining.

Asked each time the Inspector reads a `T`, so a name added or renamed shows at once; a number past the last name is shown as the number. One that throws is said in the logs, and the field shown as a number.

### MaskInEditor\<T\>

```csharp
public Schedule MaskInEditor<T>(string field, Func<World, IReadOnlyList<string>> names) where T : unmanaged
```

Has the Inspector show `field` - an `int` - of every `T` as a mask of the names `names` gives, a bit each from the lowest, to tick under Nothing and Everything, as a \[Flags\] enum is: what a component picks several of out of a list the project keeps, an agent's areas out of the Navigation settings'. Everything is -1, every bit, so a name added later is ticked too. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`

**Parameters**

- `field`
- `names`

**Returns** This schedule, for chaining.

Asked each time the Inspector reads a `T`, as [`ChoicesInEditor<T>`](abyss.core.schedule.md#choicesineditort) is; names past the 31st are given no bit.

### EditInScene\<T\>

```csharp
public Schedule EditInScene<T>(string button, SceneHandlesOf<T> handles, SceneEdited<T> edited) where T : unmanaged
```

Has the editor edit a `T` in its Scene view: a button named `button` in its Inspector section which, when on, draws the handles `handles` describes on each selected entity that has one, and changes it as `edited` says when they are dragged, added or deleted, each drag one undo step. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); released with this schedule.

**Type parameters**

- `T`

**Parameters**

- `button`: The Inspector button's label.
- `handles`: Where the handles are.
- `edited`: What dragging, adding or deleting a handle does.

**Returns** This schedule, for chaining.

The component stays plain data, and the plugin defines what its handles are and do. Handles are on the entity's XY plane, in its own units, placed by its GlobalTransform, so they rotate and scale with the entity. If either delegate throws, the exception is logged and the component left as it was.

### ToolsMenu

```csharp
public Schedule ToolsMenu(string path, Action<World> run)
```

Puts a command in the editor's Tools menu, under the plugin's package's name - the game's own first, outside any - at `path`, its folders and its name between slashes; picked, the editor runs it. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Parameters**

- `path`
- `run`

**Returns** This schedule, for chaining.

Whatever it changes in the world is one step of the undo, named as the item is, which the editor finds by keeping the world as it runs; one that changes nothing is no step. One that throws is said in the logs.

### EntityMenu

```csharp
public Schedule EntityMenu(string path, Action<World, ulong> fill)
```

Puts a kind of entity in the editor's Entity menu and the Hierarchy's Create menu, under the plugin's package's name, at `path`: picked, the editor makes an entity named as the item is, where the menu makes one, and has `fill` give it what it is made of - its components, what is under it - in the same step of the undo; made again by a redo, it is filled again. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Parameters**

- `path`
- `fill`

**Returns** This schedule, for chaining.

### ComponentMenu\<T\>

```csharp
public Schedule ComponentMenu<T>(string path, ComponentMenuAction<T> act) where T : unmanaged
```

Puts an item on the menu of every `T` the Inspector shows, at `path`: picked, `act` changes that component, which is written back as one step of the undo. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`

**Parameters**

- `path`
- `act`

**Returns** This schedule, for chaining.

Only what it changes of the component is undone. One that throws is said in the logs, and the component left as it was.

### EditorWindow

```csharp
public Schedule EditorWindow(string path, EditorWindowDraw draw)
```

Gives the editor a window, in its Window menu under the plugin's package's name - the game's own first, outside any - at `path`, its folders and its name between slashes: picked, it opens in a window of its own the first time, and wherever it was left after, and `draw` draws it once a frame while it shows. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Parameters**

- `path`
- `draw`

**Returns** This schedule, for chaining.

One that throws is said in the logs, once, and in the window until it draws again.

### EditorWindow\<T\>

```csharp
public Schedule EditorWindow<T>(string path, EditorWindowDraw<T> draw) where T : unmanaged
```

Gives the editor a window, as [`Schedule.EditorWindow`](abyss.core.schedule.md#editorwindow) does, with a state of its own: `T`, a [`WindowStateAttribute`](abyss.core.windowstateattribute.md) struct, which the editor keeps for each person from one start to the next - its fields drawn with [`EditorUi.Fields`](abyss.core.editorui.md#fieldst) - and hands to `draw` to read and change.

**Type parameters**

- `T`

**Parameters**

- `path`
- `draw`

**Returns** This schedule, for chaining.

**Exceptions**

- `InvalidOperationException`: `T` is no window's state registered in this world.

Its state is no part of the scene: changed, it is no step of the undo, and the scene is as it was saved.

### ImportFiles\<T\>

```csharp
public Schedule ImportFiles<T>() where T : FileImporter, new()
```

Has the editor import the files `T`'s [`ImportsAttribute`](abyss.core.importsattribute.md) names with it: what the plugin the engine's source generator writes for a game's or a package's importers calls, for an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`: The importer.

**Returns** This schedule, for chaining.

**Exceptions**

- `InvalidOperationException`: It is not marked [`ImportsAttribute`](abyss.core.importsattribute.md), or its extension is none.

### AddFlow

```csharp
public void AddFlow(string name, Func<Flow, Task> body)
```

Adds a flow: an async method of the game's, run once the game has started - after every plugin's [`IPlugin.BeforeFirstScene`](abyss.core.iplugin.md#beforefirstscene), the first scene active - on the engine thread, awaiting frames, seconds and loads, and stopped with the game. See [`Flow`](abyss.core.flow.md).

**Parameters**

- `name`: What it is called, as the log and the Profiler name it.
- `body`: The flow.

### Begin

```csharp
public Task Begin(SceneAddress? firstScene, bool inEditor, out GameStart start)
```

Starts the game: every plugin's [`IPlugin.BeforeFirstScene`](abyss.core.iplugin.md#beforefirstscene), one after another in the order they were built, each awaited before the next. What it gives back is over when they all are; what one throws is said in the log, and the next goes on. What runs a game calls it - the engine's player, and the editor at Play - and loads the first scene after.

**Parameters**

- `firstScene`: The scene the build opens, which a plugin may change; null for none.
- `inEditor`: Whether the editor plays it, from the scene open there.
- `start`: What the plugins are given, and say the first scene in.

### Started

```csharp
public void Started()
```

The game has started, its first scene active: every plugin's [`IPlugin.Started`](abyss.core.iplugin.md#started), then its flows.

### Stop

```csharp
public void Stop()
```

Stops this schedule's part of the game: every plugin's [`IPlugin.Stopping`](abyss.core.iplugin.md#stopping), then its async code - its token canceled, and nothing it was waiting for come back. Once; disposing does it too.

What the whole game holds - its interface and the settings it shared - goes with [`World.EndGame`](abyss.core.world.md#endgame), which what runs the game calls as it stops: an editor stops and builds again the schedules of what always runs while the game it plays goes on.

### GameViewOverlay

```csharp
public Schedule GameViewOverlay(GameViewDraw draw)
```

Gives the editor's Game view a drawing over the game's picture: `draw` draws it once a frame while the Game view shows the game, after the drawings given before it, as a phone draws its own views over a game: a stand-in for an ad, a store's sheet. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Parameters**

- `draw`

**Returns** This schedule, for chaining.

One that throws is said in the logs, once until it draws again.

### NoteInEditor\<T\>

```csharp
public Schedule NoteInEditor<T>(NotedInEditor<T> note) where T : unmanaged
```

Has the Inspector say a line under a `T`'s section, above its fields, from what its entity is now: how a component says what it will do that its fields alone do not - a mesh collider on a dynamic body meeting its mesh as its hull. For an [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) plugin's [`IPlugin.Build`](abyss.core.iplugin.md#build); let go of with this schedule.

**Type parameters**

- `T`

**Parameters**

- `note`

**Returns** This schedule, for chaining.

Asked each time the Inspector reads the entity, so it follows what changes; it says nothing where it gives null or nothing. One that throws is said in the logs, and says nothing.

### AddPlugin

```csharp
public Schedule AddPlugin(IPlugin plugin)
```

Builds a plugin into this schedule; given to a schedule's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, into the schedule they are of, which starts and stops it.

**Parameters**

- `plugin`

**Returns** The schedule it was built into, for chaining.

### AddPlugins

```csharp
public Schedule AddPlugins(Assembly assembly)
```

Builds every plugin an assembly names with [`AbyssPluginAttribute<T>`](abyss.core.abysspluginattribute-1.md) into this schedule, but those marked [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md): what a game's `Program` plays with, and so exactly what the editor plays. The ones marked [`ExecuteAlwaysAttribute`](abyss.core.executealwaysattribute.md) are built first, so their systems come first where two touch the same thing, as they do in the editor.

**Parameters**

- `assembly`

**Returns** This schedule, for chaining.

### AddPlugins

```csharp
public Schedule AddPlugins(Assembly game, IReadOnlyList<Assembly> packages)
```

Builds every plugin a game and its packages name into this schedule (see [`Schedule.AddPlugins`](abyss.core.schedule.md#addplugins)): each package's first, after the packages it needs, as `packages` has them, so a game's plugins build on its packages'.

**Parameters**

- `game`: The game's assembly.
- `packages`: Its packages' assemblies, each after the packages it needs.

**Returns** This schedule, for chaining.

### RunFixed

```csharp
public void RunFixed(float step)
```

Runs one step of `step` seconds: the [`Schedule.Input`](abyss.core.schedule.md#input) systems, then the inputs they set written into the entities this player controls, then the [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems. What a game's fixed clock does once for each step. Nothing until this schedule has run its first frame, so a game's fixed systems never run before its first frame's.

**Parameters**

- `step`: Seconds of the step: the project's Fixed Timestep.

### RunStep

```csharp
public static void RunStep(float step, params ReadOnlySpan<Schedule?> schedules)
```

Runs one step of `step` seconds of several schedules over one world, as an editor runs its own beside a game's: every one's [`Schedule.Input`](abyss.core.schedule.md#input) systems, then the inputs they set written into the entities this player controls, then every one's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, each as [`Schedule.RunFixed`](abyss.core.schedule.md#runfixed) runs them.

**Parameters**

- `step`: Seconds of the step: the project's Fixed Timestep.
- `schedules`: The schedules, in the order they run; null ones are passed over.

**Exceptions**

- `ArgumentException`: Two of them run over different worlds.

### Drawn

```csharp
public int Drawn(List<GizmoSegment> into)
```

Adds the lines each system drew with its gizmos when it last ran to `into`, system by system in the order they were added: what was drawn before a pause, while the schedule is not run.

**Parameters**

- `into`

**Returns** How many lines were added.

### Add

```csharp
public SystemId Add(string name, ReadOnlySpan<QueryTerm> terms, SystemBody body, bool? markChanged = null, StructuralAccess structural = default)
```

Adds a system.

**Parameters**

- `name`: Display name, used in diagnostics.
- `terms`: The components the system reads and writes.
- `body`: What the system does.
- `markChanged`: Whether to bump Bevy's change ticks for this system's write columns after it runs, a write per entity per column. Unset, on when it writes a component with a Rust type, which Rust may be watching (an unpublished [`Transform`](abyss.core.transform.md) write never moves the entity), off otherwise.
- `structural`: What the system may change about the shape of the world - which archetypes it may spawn, add or remove, and whether it may despawn or reparent. Defaults to [`StructuralAccess.None`](abyss.core.structuralaccess.md#none): a system that declares nothing may record nothing.

### Add

```csharp
public SystemId Add(string name, ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters, SystemBody body, bool? markChanged = null, StructuralAccess structural = default)
```

Adds a system whose query is narrowed by presence filters. No `(terms, resources, body)` overload, which would make an empty collection ambiguous: pass `default` for filters.

**Parameters**

- `name`
- `terms`
- `filters`
- `body`
- `markChanged`
- `structural`

### Add

```csharp
public SystemId Add(string name, ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters, ReadOnlySpan<ResourceTerm> resources, SystemBody body, bool? markChanged = null, StructuralAccess structural = default)
```

Adds a system declaring components, filters and resources; filters let two writers of a component run in parallel rather than one after the other.

**Parameters**

- `name`
- `terms`
- `filters`
- `resources`
- `body`
- `markChanged`
- `structural`

### AddNative

```csharp
public SystemId AddNative(string name, NativeBody body, ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters = null, bool? markChanged = null)
```

Adds a system whose body is native engine code rather than a C\# delegate.

**Parameters**

- `name`: Display name, used in diagnostics.
- `body`: The native body to run.
- `terms`: The components it reads and writes, matching the body's columns.
- `filters`: Presence constraints narrowing which entities it applies to.
- `markChanged`: See [`Add`](abyss.core.schedule.md#add).

**Exceptions**

- `ArgumentException`: The terms are not the columns the body expects.

An ordinary member of the schedule, judged by the same conflict analysis. Its terms must be exactly the columns the body expects, checked here, as a chunk carries no element sizes. It records no commands: it has no world handle, which lets it run outside the native lock.

### AddHosted

```csharp
public SystemId AddHosted(string name)
```

Adds a system the engine runs itself, such as transform propagation.

**Parameters**

- `name`: The name the engine registered the system under.

**Exceptions**

- `AbyssException`: No system is registered under that name.

A real `bevy_ecs` system needing the whole world, as a child's transform depends on its parent's in another table. A barrier: it takes `&mut World`, so nothing overlaps it; it still declares access, so a C\# system writing [`Transform`](abyss.core.transform.md) is ordered against it.

### RunBefore

```csharp
public void RunBefore(SystemId earlier, SystemId later)
```

Requires `earlier` to finish before `later` starts: what conflict analysis cannot say, such as input read before movement. For a pair that conflicts, it overrides registration order.

**Parameters**

- `earlier`
- `later`

### RunAfter

```csharp
public void RunAfter(SystemId later, SystemId earlier)
```

Requires `later` to start only after `earlier` finishes: [`Schedule.RunBefore`](abyss.core.schedule.md#runbefore), mirrored.

**Parameters**

- `later`
- `earlier`

### RunAlone

```csharp
public void RunAlone(SystemId system)
```

Makes `system` run alone: every system added before it finishes before it starts, and every one added after starts after it, whatever they touch, in the order added over any [`Schedule.RunBefore`](abyss.core.schedule.md#runbefore). For a physics step, whose contacts every later system sees, as Bevy's exclusive systems are.

**Parameters**

- `system`

### Predict

```csharp
public void Predict(SystemId system)
```

Makes `system`, one of these [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, a predicted one, as [`AbyssSystemAttribute.Predicted`](abyss.core.abysssystemattribute.md#predicted) does: on a player's machine it sees only the copies that player predicts ([`NetMovement.Predicted`](abyss.core.netmovement.md)), and runs again over the steps since each time the server's state of a step comes back different.

**Parameters**

- `system`

**Exceptions**

- `InvalidOperationException`: These are not a schedule's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems.

### Build

```csharp
public void Build()
```

Computes the execution plan from the conflict graph and any explicit ordering; the first run after a change does it, so call it to pay the cost, read [`Schedule.CriticalPathLength`](abyss.core.schedule.md#criticalpathlength), or find a cycle early.

**Exceptions**

- `InvalidOperationException`: The ordering constraints form a cycle.

### Run

```csharp
public void Run(float deltaTime)
```

Runs every system once, in registration order, on the calling thread.

**Parameters**

- `deltaTime`

### RunParallel

```csharp
public void RunParallel(float deltaTime, int maxDegreeOfParallelism = 0)
```

Runs every system once, overlapping those that do not conflict: the same result as [`Schedule.Run`](abyss.core.schedule.md#run).

**Parameters**

- `deltaTime`: Seconds since the previous frame.
- `maxDegreeOfParallelism`: Worker threads to use, or `0` for `ProcessorCount`.

### Dispose

```csharp
public void Dispose()
```

Releases every query the schedule owns.

## Constants

### LogSource

```csharp
public const string LogSource = "schedule"
```

The source a failure is written to the [`Log`](abyss.core.log.md) under, when nothing handles it.
