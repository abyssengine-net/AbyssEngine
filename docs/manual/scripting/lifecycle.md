# A game's start, flows and services

Plugin hooks run code as the game starts or stops, and flows run code that waits across frames, such as a wave of enemies or a download. Services hold objects the game keeps beside the world. [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system) introduces them.

## How a game starts and stops

### A game on its own

1. The engine registers the game's and packages' components, opens the window and reads the project settings.
2. It builds the plugins, packages first. See [The order systems run in](systems.md#the-order-systems-run-in).
3. It calls each plugin's `BeforeFirstScene` in build order, and waits for each before the next. The window shows an empty world meanwhile.
4. It opens the first scene ticked in **File ▸ Build Settings...**, unless a plugin picks another.
5. Once that scene is shown, or has failed to load, it calls each plugin's `Started`, then starts the flows in the order they were added.
6. Each frame, before the systems run, code whose `await` is over continues.
7. When the game is asked to quit, by `world.Application.Quit()`, the window's close button or Alt+F4, it finishes the frame and calls each plugin's `Stopping` with the world still there. Then it ends its async code and closes.

### In the editor

**Play** loads the game's C# fresh and runs steps 2 to 6 on the open scene. `BeforeFirstScene` runs, but any first scene it picks is ignored. **Stop**, `world.Application.Quit()`, or a rebuild of the scripts during Play runs step 7. The editor then disposes the services added since Play and puts the world back as it was.

Plugins marked `[ExecuteAlways]` or `[EditorOnly]` run while you edit. They start when the editor loads the game's scripts, which every Play does, and stop before each new load. `GameStart.InEditor` is true for every plugin the editor starts. `world.GameMode` says whether the game is being edited, playing or paused.

### In a browser

A browser game runs until its page closes. `world.Application.Quit()` does nothing there (`world.Application.CanQuit` is false), and `Stopping` isn't called when the page closes. Save the player's changes as they happen.

## A plugin's hooks

`IPlugin` has three optional hooks besides `Build`. Each runs between frames on the engine thread, where your code has the world to itself.

```csharp
using System.Net.Http;
using Abyss.Core;
using MyGame;

[assembly: AbyssPlugin<Online>]

namespace MyGame;

public sealed class Online : IPlugin
{
    public void Build(Schedule schedule)
    {
        schedule.World.Services.Add(new HttpClient());
    }

    // Before any scene is read: the first scene waits until this is over.
    public async Task BeforeFirstScene(GameStart start)
    {
        HttpClient http = start.World.Services.Get<HttpClient>();
        string level = await http.GetStringAsync("https://example.com/todays-level", start.Stopping);
        start.FirstScene = SceneAddress.FromId(AssetGuid.Parse(level));
    }

    // The first scene is there.
    public void Started(World world) => Log.Info("The first scene is open.");

    // Stop, quitting, the scripts built again: save and sign out here.
    public void Stopping(World world) => Log.Info("Stopping.");
}
```

| Hook | When it runs | Use it for |
| --- | --- | --- |
| `Task BeforeFirstScene(GameStart start)` | Before the first scene loads, each plugin's awaited before the next. | Reading a save, signing in, fetching setup data, choosing the first scene. It can await. |
| `void Started(World world)` | Once the first scene is shown, before the flows start. | Work that needs the first scene's entities. |
| `void Stopping(World world)` | As the game stops, before its async code ends. | Saving, signing out, closing what the game opened. It can't await. |

`GameStart` has what a [flow](#flows) has, such as the world, the `Stopping` token, assets, scenes, packs and the waits. Set its `FirstScene` to a scene's key, such as `Addresses.Scenes.Title`, or to `SceneAddress.FromId(id)` for an id kept in a save. Null opens no scene. A later plugin's choice replaces an earlier one's.

A hook that throws is logged as `Online could not start: ...` or `could not stop`, and the next plugin's hook still runs.

## Flows

A flow is an async method that runs over many frames. Add it in `Build`. It starts after every plugin's `Started` and ends with the game. A flow added later, from a hook, starts right away.

```csharp
schedule.AddFlow("Waves", static async flow =>
{
    PrefabId enemy = flow.Assets.LoadPrefab(Addresses.Enemy);
    if (await flow.Loaded(enemy) != AssetState.Loaded)
    {
        return;
    }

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
| `NextFrame()` | At the next frame, before its systems run. |
| `Seconds(seconds)` | After that many seconds of game time, which stops while paused and follows the time scale. |
| `Until(() => ...)` | Once the function returns true. It's checked once a frame. |
| `Loaded(id)` | Once a prefab, mesh, material, image or sound clip has loaded or failed, with its `AssetState`. For a scene, its `SceneState`: `Active`, `Ready` for a held scene, or `None` if it failed. |
| `Unloaded(scene)` | Once the scene is gone. |
| `AnimationEvent<T>(animator)` | With the next event of type `T` that a clip fires on the animator. |
| `Play(animator, clip)` | True once the clip plays to its end, or false if it was stopped, replaced or refused. |
| `Ended(action)` | Once an action from `world.Play` has ended. |
| `Rebind(input, action)` | With what the player pressed for an action, or null if they canceled. See [Rebinding](../input/actions.md#rebinding). |
| `Prepare(...)` | Once what the game will draw has been drawn once out of sight, so it won't hold up a frame later. |

Between waits, a flow changes the world directly, such as with `flow.World.Instantiate`, `flow.Scenes.Load` or `flow.World.SetLayer`, or applies its own buffer from `flow.World.CreateCommandBuffer()` with `flow.World.Apply`. An exception in a flow is logged as `the flow Waves failed: ...`. A flow that ends because the game stopped logs nothing.

## Async code on the engine thread

Whatever a hook or flow awaits, the code after the `await` runs on the engine thread, once a frame before the systems, so it can change the world freely. The awaited work itself, such as a web request, runs wherever .NET runs it.

- `flow.Seconds` waits in game time. `await Task.Delay(...)` waits in real time, and keeps going while the game is paused.
- `await Task.Run(...)` runs work on another thread and comes back with the result.
- `ConfigureAwait(false)` doesn't come back to the engine thread, so code after it must not touch the world. Leave it out of game code.
- The `Stopping` token, the same as `start.Stopping`, `flow.Stopping` and `schedule.Stopping`, is canceled as the game stops. Nothing the game awaits comes back after that. Pass the token to anything that takes one, such as `HttpClient`, so the work stops too.
- An exception from an `async void` method after an `await` is logged. A `Task` you don't await fails without a message, so await what you start.

### A system cannot wait

A system's context exists only while it runs, so a system can't start async code. Have the system set a resource, and a flow wait for it:

```csharp
ResourceType<Doorbell> bell = world.RegisterResource<Doorbell>();
world.InsertResource(bell);

// The system notices.
schedule.Add("Ring", [visitor.Read()], default, [bell.Write()], static context =>
{
    if (context.Chunks.EntityCount > 0)
    {
        context.ResourceMut<Doorbell>(0).Value.Rung = true;
    }
});

// The flow acts, over as many frames as it takes.
schedule.AddFlow("Answer", async flow =>
{
    World world = flow.World;
    while (true)
    {
        await flow.Until(() => world.ResourceValue(bell).Rung);
        world.ResourceValue(bell).Rung = false;
        await flow.Seconds(1.5f);
        Log.Info("Coming!");
    }
});
```

Between frames, `world.ResourceValue(resource)` reads and writes a resource in place, and `world.Settings<T>()` gives you a project's settings.

## Services

`world.Services` holds objects a game keeps outside the ECS, such as an `HttpClient` or a store's SDK, one of each type.

| Call | Description |
| --- | --- |
| `Add(service)` | Adds it. Throws if there's already one of that type. |
| `Get<T>()` | The service of type `T`. Throws if there's none. |
| `TryGet<T>(out T? service)` | The same, but returns false if there's none. |
| `Remove<T>()` | Removes it. Disposing it is up to you. |

A plugin adds its services in `Build`. A hook finds them through `start.World.Services` or its `world`, a flow through `flow.World.Services`, and a system through `context.Services`. Packages add theirs the same way, such as `context.Services.Get<Physics2D>()`. Adding and finding are thread-safe, but a service used from several threads must be thread-safe itself, as `HttpClient` is. A parallel system's slices can't reach services, so get what they need before the loop.

In the editor, Stop removes the services the game added since Play, last first, and disposes each `IDisposable` one.

## In the Scripting API

- [IPlugin](../../api/abyss.core.iplugin.md): `Build` and the three hooks.
- [GameStart](../../api/abyss.core.gamestart.md): what `BeforeFirstScene` gets, and the first scene.
- [Flow](../../api/abyss.core.flow.md) and [GameCode](../../api/abyss.core.gamecode.md): code that waits across frames, and its waits.
- [Services](../../api/abyss.core.services.md): objects a game keeps beside the world.
- [GameApplication](../../api/abyss.core.gameapplication.md): `Quit`, and whether the game runs in the editor or a browser.
- [GameMode](../../api/abyss.core.gamemode.md): whether the game is being edited, playing or paused.

## See also

- [Systems and schedules](systems.md)
- [C# in a game](../concepts/csharp.md)
- [Player preferences](preferences.md)
