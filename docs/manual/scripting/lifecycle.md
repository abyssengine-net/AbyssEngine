# A game's start, flows and services

Plugin hooks run code as the game starts or stops, and flows run code that waits across frames, such as a wave of enemies or a download. Services hold objects the game keeps beside the world. [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system) introduces them.

## How a game starts and stops

1. The engine opens the window and builds the plugins, packages first (see [The order systems run in](systems.md#the-order-systems-run-in)).
2. It calls each plugin's `BeforeFirstScene` in build order, awaiting each before the next.
3. It opens the first scene ticked in **File ▸ Build Settings...**, or the one a plugin picks.
4. Once that scene is shown, or has failed to load, it calls each plugin's `Started` and starts the flows.
5. When the game quits, by `world.Application.Quit()`, by closing the window or by a Mac's Quit, it calls each plugin's `Stopping`, ends its async code and closes. A game can ask before closing the window ends it (see [Asking before the game ends](../graphics/display.md#asking-before-the-game-ends)).

In the editor, **Play** runs steps 1 to 4 on the open scene and ignores the first scene a plugin picks. **Stop** runs step 5. Plugins marked `[ExecuteAlways]` or `[EditorOnly]` also run while you edit. `world.GameMode` says whether the game is being edited, playing or paused.

A browser game doesn't call `Stopping` when its page closes, and `Quit()` does nothing there (`world.Application.CanQuit` is false). Save the player's changes as they happen.

## A plugin's hooks

`IPlugin` has three optional hooks besides `Build`. Each runs between frames on the engine thread, with the world to itself.

```csharp
[assembly: AbyssPlugin<Online>]

public sealed class Online : IPlugin
{
    public void Build(Schedule schedule) => schedule.World.Services.Add(new HttpClient());

    public async Task BeforeFirstScene(GameStart start)
    {
        HttpClient http = start.World.Services.Get<HttpClient>();
        string level = await http.GetStringAsync("https://example.com/todays-level", start.Stopping);
        start.FirstScene = SceneAddress.FromId(AssetGuid.Parse(level));
    }
}
```

| Hook | Runs |
| --- | --- |
| `Task BeforeFirstScene(GameStart start)` | Before the first scene loads. It can await, such as to sign in. |
| `void Started(World world)` | Once the first scene is shown, before the flows start. |
| `void Stopping(World world)` | As the game stops, to save and sign out. It can't await. |

`GameStart` has what a [flow](#flows) has. Set its `FirstScene` to a scene's key, such as `Addresses.Scenes.Title`, or to null for no scene. A hook that throws is logged, and the next plugin's hook still runs.

## Flows

A flow is an async method that runs over many frames. Add it in `Build`. It starts after every plugin's `Started` and ends with the game. A flow added from a hook starts right away.

```csharp
schedule.AddFlow("Waves", static async flow =>
{
    PrefabId enemy = flow.Assets.LoadPrefab(Addresses.Enemy);
    await flow.Loaded(enemy);
    for (int wave = 0; wave < 10; wave++)
    {
        flow.World.Instantiate(enemy, new Vector3(wave * 2f, 0f, 0f), Quaternion.Identity);
        await flow.Seconds(2f);
    }
});
```

A flow has `World`, `Stopping`, `Assets`, `Scenes`, `Packs` and `Name`, and these waits:

| Wait | Returns |
| --- | --- |
| `NextFrame()` | At the next frame. |
| `Seconds(seconds)` | After that many seconds of game time. |
| `Until(() => ...)` | Once the function returns true, checked once a frame. |
| `Loaded(id)` | Once an asset or scene has loaded or failed, with its state. |
| `Unloaded(scene)` | Once the scene is gone. |
| `AnimationEvent<T>(animator)` | With the animator's next event of type `T`. |
| `Play(animator, clip)` | Whether the clip played to its end. |
| `Ended(action)` | Once an action from `world.Play` has ended. |
| `Rebind(input, action)` | With what the player pressed, or null if they canceled. See [Rebinding](../input/actions.md#rebinding). |
| `Prepare(...)` | Once what the game will draw has been drawn out of sight, so it won't hold up a frame later. |
| `Tween(entity, field, to, seconds)` | Whether the tween got there. See [Tweens](../animation/tweens.md). |
| `Ended(tween)` | Whether a tween from `world.Tween` got there. |

Between waits, a flow changes the world directly, such as with `flow.World.Instantiate` or `flow.Scenes.Load`. An exception in a flow is logged. The [Profiler](../editor/profiler.md) shows each flow's time by its name.

Each wait is a `ValueTask`, which the engine reuses once it is awaited, so a flow that waits every frame makes no garbage. Await each wait once. To wait for two things at once, start both, then await each:

```csharp
ValueTask<bool> fade = flow.Tween(sign, Fields.Sprite.Color, to: clear, seconds: 0.3f);
await flow.Tween(sign, Fields.Transform.Scale, to: Vector3.Zero, seconds: 0.3f);
await fade;
```

`Task.WhenAll` takes them through `.AsTask()`.

## Async code on the engine thread

Code after an `await` in a hook or flow runs on the engine thread, once a frame before the systems, so it can change the world.

- `await Task.Delay(...)` waits in real time, even while the game is paused.
- `await Task.Run(...)` runs work on another thread and comes back with the result. In a browser it runs between frames instead (see [Code that differs in a browser](../web/javascript.md#code-that-differs-in-a-browser)).
- Code after `ConfigureAwait(false)` isn't on the engine thread and must not touch the world. Leave it out of game code.
- The `Stopping` token is canceled as the game stops, and nothing the game awaits comes back after that. Pass it to anything that takes one.
- A `Task` you don't await fails without a message.
- A system can't start async code. Have it set a resource, and a flow wait for it with `await flow.Until(() => flow.World.ResourceValue(bell).Rung)`.

## Services

`world.Services` holds objects a game keeps outside the ECS, such as an `HttpClient` or a store's SDK, one of each type.

| Call | Description |
| --- | --- |
| `Add(service)` | Adds it. Throws if there's already one of that type. |
| `Get<T>()` | The service of type `T`. Throws if there's none. |
| `TryGet<T>(out T? service)` | Returns false if there's none. |
| `Remove<T>()` | Removes it without disposing it. |

A plugin adds its services in `Build`, and a system finds them through `context.Services`. A parallel system's slices can't reach them. A service used from several threads must be thread-safe itself. In the editor, Stop removes and disposes the services the game added since Play.

## In the Scripting API

- [IPlugin](../../api/abyss.core.iplugin.md) and [GameStart](../../api/abyss.core.gamestart.md): the hooks.
- [Flow](../../api/abyss.core.flow.md) and [GameCode](../../api/abyss.core.gamecode.md): code that waits across frames.
- [Services](../../api/abyss.core.services.md): objects a game keeps beside the world.
- [GameApplication](../../api/abyss.core.gameapplication.md) and [GameMode](../../api/abyss.core.gamemode.md): quitting, and whether the game is being edited or played.

## See also

- [Systems and schedules](systems.md)
- [C# in a game](../concepts/csharp.md)
- [Player preferences](preferences.md)
