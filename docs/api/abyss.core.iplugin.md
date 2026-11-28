# IPlugin

Interface in `Abyss.Core`, from `Abyss.Core`.

A part of a game: what it adds to a schedule when the game plays.

```csharp
public interface IPlugin
```

## Remarks

**Bevy's shape, for the game's C\# half:** as a Bevy `Plugin`'s `build` adds systems to an app, this adds C\# systems to a [`Schedule`](abyss.core.schedule.md). Built each time the game starts playing (in its `Program`, and in the editor at every Play), so what it keeps starts fresh each time. One marked [`ExecuteAlwaysAttribute`](abyss.core.executealwaysattribute.md) runs while the game is edited too, one marked [`EditorOnlyAttribute`](abyss.core.editoronlyattribute.md) only in the editor; the editor builds those as it opens the game and again at every Play.

Its components are registered already: reach them with [`World.Component`](abyss.core.world.md#componentt) on `schedule.World`; registering again declares a second component nothing carries.

```csharp
[assembly: AbyssPlugin<OrbitGame>]

internal sealed class OrbitGame : IPlugin
{
    public void Build(Schedule schedule) =>
        Wobbling.Add(schedule, schedule.World.Transform(), schedule.World.Component<Wobble>());
}
```

**Code that is no system's** has three optional places, each run between frames on the engine thread: [`IPlugin.BeforeFirstScene`](abyss.core.iplugin.md#beforefirstscene), which may await and choose the first scene; [`IPlugin.Started`](abyss.core.iplugin.md#started), once it is open; and [`IPlugin.Stopping`](abyss.core.iplugin.md#stopping). What it keeps outside the ECS goes in [`World.Services`](abyss.core.world.md#services), and what runs over frames in a flow, [`AddFlow`](abyss.core.schedule.md#addflow).

## Methods

### Build

```csharp
void Build(Schedule schedule)
```

Adds the plugin's systems to a schedule the game is about to play.

**Parameters**

- `schedule`

### BeforeFirstScene

```csharp
Task BeforeFirstScene(GameStart start)
```

Runs before the game's first scene is read, every plugin's in turn, the scene waiting until each is over: to read a save, sign in, fetch what the game is set up with, and say which scene it opens ([`GameStart.FirstScene`](abyss.core.gamestart.md#firstscene)). It may await; what follows an await comes back to the engine thread. In the editor it runs at Play, the open scene playing.

**Parameters**

- `start`: The game starting: the world, the scene it opens, and what to wait with.

### Started

```csharp
void Started(World world)
```

Runs once the game has started, its first scene active, before its flows start.

**Parameters**

- `world`: The world, the plugin's own until it returns.

### Stopping

```csharp
void Stopping(World world)
```

Runs as the game stops - Stop in the editor, quitting, the game's scripts built again - before its async code is stopped: to save, to sign out, to close what it opened.

**Parameters**

- `world`: The world, as the game left it.
