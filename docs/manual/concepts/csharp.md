# C# in a game

Your game's code is C#. You declare components, write systems that run on them, and add the systems with plugins.

## A game's C# project

A game is a folder with a C# project in it. **New Project** in the Hub makes one from a template:

```text
MyGame/
  MyGame.csproj      the game's C# project
  assets/            scenes, models, textures, prefabs
  scripts/           the game's C#
  settings/          the project's settings, a JSON file each
```

The project file names the engine as an MSBuild SDK:

```xml
<Project Sdk="AbyssEngine.Sdk/0.7.1" />
```

The SDK builds the game with .NET 10, with unsafe code and nullable references on, and adds the engine's source generators. The entry point in `scripts/Program.cs` is one line:

```csharp
[STAThread]
public static int Main(string[] args) => AbyssGame.Run(args);
```

`AbyssGame` is generated. It registers your components and starts the engine. Put every type in your game's namespace, which is the project's name by default, or one inside it. A type outside it is build error `ABYSS027`. The examples in this manual leave out the `namespace` line and most `using` lines.

## Declaring a component

A component is a `partial struct` marked `[AbyssComponent]`. **Component Script** in the Project panel makes one in `scripts`:

```csharp
using System.Runtime.InteropServices;
using Abyss.Core;

namespace MyGame;

[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swing
{
    [Range(1f, 20f)]
    [Tooltip("How long it stays open, or shut, in seconds.")]
    public float Every = 4f;

    [HideInInspector]
    public float Since;

    public int Slams;
}
```

A field's initializer is its starting value. **Add Component**, a spawn, and a scene that leaves the field out all use it.

`[AbyssComponent]` has two settings:

| Property | Description |
| --- | --- |
| `Name` | The name the engine knows the component by. The default is the type's full name. |
| `Page` | The page that the **?** on the component's header opens, and F1 over it. Use a whole address, such as `[AbyssComponent(Page = "https://example.com/docs/swing")]`, or a path in this manual. Without it, the header has no **?**. |

A field can hold:

- A number (`byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double`) or a `bool`.
- A `Vector2`, `Vector3` or `Vector4`, or a struct whose fields are of these kinds.
- An enum, shown as a list, or a `[Flags]` enum, shown as ticks.
- A fixed list, `FixedList8<T>` up to `FixedList128<T>`, or fixed text, `FixedText32` up to `FixedText256`. For a list that grows, see [Lists](../scripting/lists.md).
- Text of any length, `SharedText` (see [Texts](../scripting/texts.md)).
- A `LocalizedString`, shown in the player's language (see [Strings in components](../localization/strings.md#strings-in-components)).
- A reference: `PrefabRef`, `AssetRef<T>`, `EntityRef` or `FileRef` (see [References in components](assets.md#references-in-components)).
- A `LayerMask`, shown as layers to tick.

A field of another type, such as a `char` or a `decimal`, is still stored, but the Inspector doesn't show it, and the build warns with `ABYSS013`.

These attributes change how the Inspector shows a field:

| Attribute | What it does |
| :--- | :--- |
| `[Range(min, max)]` | Shows a slider, and keeps dragged or typed values in the range. Systems can still write any value. |
| `[Tooltip("...")]` | Shows the text when the pointer rests on the field's name. |
| `[HideInInspector]` | Hides the field, except in the Debug view. It's still saved. |
| `[ColorUsage]` | Shows a `Vector3` or `Vector4` as a color swatch. `[ColorUsage(false)]` hides alpha, and `[ColorUsage(true, true)]` allows HDR values past 1. |
| `[FileKind(".abynav")]` | Makes a `FileRef` slot take only files with that extension. |
| `[FormerlySerializedAs("Old")]` | Keeps a field's saved value when you rename it. On the struct, it keeps a renamed component's values. |
| `[SerializeAllFields]` | On the struct, makes scenes save every field, so changing a default later doesn't change saved scenes. |

## Writing a system

Mark a static method `[AbyssSystem]` in a `partial` type. Its parameters are the system's query, and the generator writes an `Add` method for it:

```csharp
public static partial class Wobbling
{
    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Bob(ref Transform transform, ref Wobble wobble, in SystemContext context)
    {
        wobble.Phase = (wobble.Phase + (wobble.Speed * context.DeltaTime)) % MathF.Tau;
        transform.TranslationY = wobble.Height * MathF.Sin(wobble.Phase);
    }
}

// In a plugin's Build:
Wobbling.AddBob(schedule, world.Transform(), world.Component<Wobble>());
```

| Parameter | Meaning |
| :--- | :--- |
| `ref T` / `in T` | Write or read component `T`, one entity at a time |
| `Span<T>` / `ReadOnlySpan<T>` | Write or read component `T`, a whole chunk at a time; you write the loop |
| `DynamicList<T>` / `ReadOnlyDynamicList<T>` | Write or read [list](../scripting/lists.md) `T`, one entity at a time; `ListColumn<T>` / `ReadOnlyListColumn<T>` a chunk's |
| `ChildrenView` | Read the entities under each entity, its [children](../scripting/transforms.md#reading-children); `ChildrenColumn` a chunk's. Passed `world.Children()` |
| `NameView` | Read each entity's [name](../scripting/transforms.md#names); `NameColumn` a chunk's. Passed `world.Name()` |
| `Res<T>` / `ResMut<T>` | Read or write resource `T` |
| `in SystemContext` | The frame's `DeltaTime`, plus commands, assets, scenes, input and gizmos |

Keep `[MethodImpl(MethodImplOptions.AggressiveInlining)]` on a per-entity system. Without it, the system runs several times slower, and the build warns with `ABYSS010`. `Fixed = true` runs the system at the fixed rate, and `Parallel = true` spreads it across cores (see [How a frame runs](ecs.md#how-a-frame-runs)).

The generated forms don't give you entity ids. A system that needs them, such as one that despawns entities, is written by hand with `schedule.Add`. You give it its terms and a body that loops over the chunks:

```csharp
schedule.Add("Doors", [swing.Write()], default, [clips.Write()], context =>
{
    ref DoorClips loaded = ref context.ResourceMut<DoorClips>(0).Value;
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Swing> doors = chunk.GetSpan<Swing>(0);
        ReadOnlySpan<ulong> entities = chunk.Entities;
        // ...
    }
}, structural: StructuralAccess.None.AndAnimate);
```

Columns are numbered in the order of the terms, and resources in the order of the resource terms. `Log.Info`, `Log.Warning` and `Log.Error` write to the **Logs** panel.

## Plugins

A plugin adds systems to the game. It implements `IPlugin`, and the assembly names it once:

```csharp
using Abyss.Core;
using MyGame;

[assembly: AbyssPlugin<MyGamePlugin>]

namespace MyGame;

public sealed class MyGamePlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        Wobbling.AddBob(schedule, world.Transform(), world.Component<Wobble>());
    }
}
```

`Build` runs when a built game starts and at every Play in the editor, so the plugin's fields start fresh each time. Get your components with `world.Component<T>()`. Registering one again makes a second component that no entity has.

A package's plugins are built before your game's. Plugins in one assembly are built in no set order, so a plugin that needs another builds it with `schedule.AddPlugin`.

| Attribute | Description |
| --- | --- |
| `[ExecuteAlways]` | The plugin's systems also run while you edit, and what they change is saved with the scene. A system that should act only in Play checks `world.GameMode`. |
| `[EditorOnly]` | The plugin runs in the editor only. A built game leaves it out. |

An `[EditorOnly]` plugin can:

- Draw over the Scene panel with `context.Gizmos`, and read the selection from `context.Selection`.
- Give a component handles in the Scene panel with `schedule.EditInScene`.
- Add a note under a component in the Inspector with `schedule.NoteInEditor`.
- Add menu items with `schedule.ToolsMenu`, `schedule.EntityMenu` and `schedule.ComponentMenu`.
- Open a window of its own with `schedule.EditorWindow`.

## Resources

A resource is an `unmanaged` struct that the world holds once. Register it and set its value in `Build`:

```csharp
ResourceType<Score> score = world.RegisterResource<Score>();
world.InsertResource(score);
world.ResourceValue(score) = new Score { Lives = 3 };

Scoring.AddCount(schedule, score);   // a system taking ResMut<Score>
```

Registering the same type again returns the same resource. Stop in the editor puts resources back to their values at Play.

## Project settings declared in code

A struct marked `[ProjectSettings]` becomes a page in **Edit ▸ Project Settings**, a file under `settings`, and a resource every world has from the start:

```csharp
[ProjectSettings("Difficulty")]
public partial struct DifficultySettings
{
    [Range(0, 100)]
    [Tooltip("How much a hit from an enemy takes away.")]
    public int EnemyDamage = 10;

    public float SpawnEvery = 2f;
}
```

This page saves to `settings/difficulty.json`, which a built game carries. A system reads it as `Res<DifficultySettings>`, which you get with `world.Resource<DifficultySettings>()`. Other code uses `world.Settings<DifficultySettings>()`. Changes a game makes while it plays last only for that run.

## Data assets declared in code

A struct marked `[DataAsset]` is a kind of asset file that you create in the Project panel and edit in the Inspector:

```csharp
[DataAsset("Weapon", Menu = "Combat")]
public partial struct Weapon
{
    [Range(0, 100)] public int Damage = 10;
    public float Cooldown = 0.5f;
}

[AbyssComponent]
public partial struct Wielder
{
    public AssetRef<Weapon> Held;   // a slot that accepts only Weapon assets
}
```

**Create ▸ Combat ▸ Weapon** makes a `.asset` file. A system reads it with `context.Assets.Data(wielder.Held)`, which loads it the first time and keeps it.

## Code that is not a system

A system runs once a frame and returns, so it can't wait. For work that takes time, such as a download, use a flow, a plugin hook or a service. They run on the engine thread between frames, where your code can change the world freely.

A **flow** is an async method the schedule starts once the game has started:

```csharp
schedule.AddFlow("Moons", static async flow =>
{
    while (true)
    {
        await flow.Seconds(4f);   // the game's time: none passes while it is paused
        SceneId moons = flow.Scenes.Load(Addresses.Scenes.Moons, SceneMode.Additive);
        await flow.Loaded(moons);

        await flow.Seconds(4f);
        flow.Scenes.Unload(moons);
        await flow.Unloaded(moons);
    }
});
```

A flow waits with `NextFrame`, `Seconds`, `Until`, `Loaded` and `Unloaded`. Code after an `await` runs on the engine thread, even when what it awaited, such as a web request, ran elsewhere. Waiting for a task with `.Result` or `.Wait()` freezes the game, so it's build error `ABYSS044`. See [A frozen frame](../editor/logs-and-crash-reports.md#a-frozen-frame).

A plugin can also implement these hooks:

| Hook | Description |
| --- | --- |
| `BeforeFirstScene(GameStart start)` | Runs before the first scene opens. It can await, and pick that scene. |
| `Started(World world)` | Runs once the first scene is open. |
| `Stopping(World world)` | Runs as the game stops, to save or sign out. |

**Services** hold objects that aren't ECS data, such as an `HttpClient` or a connection, one of each type:

```csharp
schedule.World.Services.Add(new HttpClient());
HttpClient http = context.Services.Get<HttpClient>();   // from a system, a flow or a hook
```

When the game stops, the `Stopping` token is canceled, awaited code doesn't resume, and the editor disposes the services the game added. That happens on Stop, on quitting, and when the scripts are rebuilt.

## Typed keys for assets

When you tick an asset **Addressable**, the build writes a typed key for it, and you load the asset by that key:

```csharp
PrefabId enemy = context.Assets.LoadPrefab(Addresses.Enemy);
ClipId run = context.Assets.LoadClip(Addresses.Characters.Fox.Run);   // a clip of characters/fox.glb
SceneId level = context.Scenes.Load(Addresses.Levels.First);
IReadOnlyList<PrefabId> wave = context.Assets.LoadPrefabs(Labels.Wave1);
```

A key has its asset's kind, so passing a clip where a prefab goes doesn't compile. Loading by a string is build error `ABYSS026`. See [Keys in code](assets.md#keys-in-code).

## Changing code while the editor is open

Save your C# and switch back to the editor, or press Ctrl+R (**File ▸ Refresh**). The editor builds and reloads your scripts, and keeps the scene as it was. Components keep their values by field name. To keep a value when you rename a field, add `[FormerlySerializedAs]`.

Every Play loads your C# fresh, as a built game starts, so static fields start at their initializers. `[ExecuteAlways]` and `[EditorOnly]` plugins are built again too.

Your game's Rust is loaded only when the editor starts. See [Rust in a game](rust.md).

## In the Scripting API

- [AbyssComponentAttribute](../../api/abyss.core.abysscomponentattribute.md) and [AbyssSystemAttribute](../../api/abyss.core.abysssystemattribute.md): a component and a system declared.
- [IPlugin](../../api/abyss.core.iplugin.md), [ExecuteAlwaysAttribute](../../api/abyss.core.executealwaysattribute.md) and [EditorOnlyAttribute](../../api/abyss.core.editoronlyattribute.md): what adds systems, and when they run.
- [ProjectSettingsAttribute](../../api/abyss.core.projectsettingsattribute.md) and [DataAssetAttribute](../../api/abyss.core.dataassetattribute.md): settings and data assets declared.
- [Flow](../../api/abyss.core.flow.md): code that waits across frames.
- [PrefabRef](../../api/abyss.core.prefabref.md) and [EntityRef](../../api/abyss.core.entityref.md): fields that name a prefab and an entity.

## See also

- [Entities, components and systems](ecs.md)
- [Systems and schedules](../scripting/systems.md)
- [A game's start, flows and services](../scripting/lifecycle.md)
- [Rust in a game](rust.md)
