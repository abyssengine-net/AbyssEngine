# C# in a game

Your game's code is C#. You declare components, write systems that run on them, and add the systems with plugins.

## A game's C# project

**New Project** in the Hub makes a game's folder and C# project from a template. Your C# goes in `scripts/`. The project file names the engine as an MSBuild SDK:

```xml
<Project Sdk="AbyssEngine.Sdk/0.23.0" />
```

Put every type in your game's namespace, the project's name by default, or one inside it. A type outside it is build error `ABYSS027`. The examples in this manual leave out the `namespace` line and most `using` lines.

The build writes these classes into your game's namespace, so don't give a class of your own one of their names: `Addresses`, `Labels`, `Shaders`, `Actions`, `Strings`, `Layers`, `Fields` and `AbyssGame`. A class of yours with one of them stops the build.

## Declaring a component

A component is a `partial struct` marked `[AbyssComponent]`. **C# Script** in the Project panel makes one in `scripts`, with a system and a plugin that use it (see [New scripts](../editor/project-panel.md#new-scripts)). A component on its own looks like this:

```csharp
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swing
{
    [Range(1f, 20f)]
    [Tooltip("How long it stays open, or shut, in seconds.")]
    public float Every = 4f;

    [HideInInspector]
    public float Since;
}
```

A field's initializer is its starting value. `[AbyssComponent]` has two settings:

| Property | Description |
| --- | --- |
| `Name` | The name the engine knows the component by. The default is the type's full name. |
| `Page` | The page that the **?** on the component's header opens. Use a whole address or a path in this manual. |

A field can hold numbers, `bool`, vectors, enums, and structs of these. It can also hold fixed lists (`FixedList8<T>` to `FixedList128<T>`), fixed text (`FixedText32` to `FixedText256`), [`SharedText`](../scripting/texts.md), a [`LocalizedString`](../localization/strings.md#strings-in-components), a `LayerMask`, a [`NetPlayer`](../multiplayer/replication.md), and [references](assets.md#references-in-components). For a list that grows, see [Lists](../scripting/lists.md). The Inspector doesn't show a field of another type, and the build warns with `ABYSS013`. The Inspector shows a `Quaternion` field as three angles in degrees, as it shows a transform's rotation, and a clip animates it as a rotation.

A `Color` field shows as a swatch that opens the color picker. A `Color` is what every color in the engine is: red, green and blue in sRGB from 0 to 1, as a screen shows them and a paint program picks them, and alpha last. `new Color(1f, 0.5f, 0f)` is opaque orange, and `Color.Hex("#FF8000")` the same from a hex code. Past 1 is an HDR color's light. `ToLinear()` gives the numbers light adds up in, for your own math.

| Attribute | Description |
| --- | --- |
| `[Range(min, max)]` | Shows a slider, and keeps dragged or typed values in the range. |
| `[Tooltip("...")]` | Shows the text when the pointer rests on the field's name. |
| `[HideInInspector]` | Hides the field. It's still saved. |
| `[ColorUsage]` | On a `Color`: `[ColorUsage(false)]` hides alpha, `[ColorUsage(true, true)]` allows HDR. |
| `[FileKind(".abynav")]` | Makes a `FileRef` slot take only files with that extension. |
| `[FormerlySerializedAs("Old")]` | Keeps saved values when you rename a field, the struct or an enum's value. |
| `[SerializeAllFields]` | On the struct, makes scenes save every field. |

When a scene has a component your code no longer declares, for example while the code doesn't build, its entities keep what it holds, references and strings included, and saving the scene writes it back unchanged. Once a component of that name is declared again, it gets those values by field name.

## Writing a system

Mark a static method `[AbyssSystem]` in a `partial` type. Its parameters are the system's query. The build writes an `Add` method for it, such as `AddBob`, which a [plugin](#plugins) calls:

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
```

| Parameter | Meaning |
| --- | --- |
| `ref T` / `in T` | Write or read component `T`, one entity at a time |
| `Span<T>` / `ReadOnlySpan<T>` | Write or read component `T`, a chunk at a time |
| `DynamicList<T>` / `ReadOnlyDynamicList<T>` | Write or read [list](../scripting/lists.md) `T` |
| `ChildrenView` | Read each entity's [children](../scripting/transforms.md#reading-children), passed `world.Children()` |
| `NameView` | Read each entity's [name](../scripting/transforms.md#names), passed `world.Name()` |
| `Res<T>` / `ResMut<T>` | Read or write resource `T` |
| `in SystemContext` | `DeltaTime`, commands, assets, scenes, input and gizmos |

Keep `[MethodImpl(MethodImplOptions.AggressiveInlining)]` on a per-entity system. Without it, the system runs several times slower (warning `ABYSS010`). `Fixed = true` runs the system at the fixed rate, and `Parallel = true` spreads it across cores (see [How a frame runs](ecs.md#how-a-frame-runs)).

A system that needs entity ids, such as one that despawns entities, is written by hand with `schedule.Add` (see [Changing the world](ecs.md#changing-the-world)). `Log.Info`, `Log.Warning` and `Log.Error` write to the **Logs** panel. An interpolated message, such as `Log.Info($"Score: {score}")`, is written without making a string, so logging every frame makes no garbage.

## Plugins

A plugin adds systems to the game. It implements `IPlugin`, and the assembly names it once:

```csharp
[assembly: AbyssPlugin<MyGamePlugin>]

public sealed class MyGamePlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        Wobbling.AddBob(schedule, world.Transform(), world.Component<Wobble>());
    }
}
```

`Build` runs when a built game starts and at every Play in the editor. A plugin that needs another plugin builds it with `schedule.AddPlugin`.

A plugin marked `[ExecuteAlways]` also runs its systems while you edit, and what they change is saved with the scene. Check `world.GameMode` to act only in Play.

A plugin marked `[EditorOnly]` runs in the editor only. It can draw over the Scene panel with `context.Gizmos`, add handles with `schedule.EditInScene`, and add a note in the Inspector with `schedule.NoteInEditor`. It adds menu items with `schedule.ToolsMenu`, `schedule.EntityMenu` and `schedule.ComponentMenu`, and a window with `schedule.EditorWindow`.

## Resources

A resource is an `unmanaged` struct that the world holds once. Register it and set its value in `Build`:

```csharp
ResourceType<Score> score = world.RegisterResource<Score>();
world.InsertResource(score);
world.ResourceValue(score) = new Score { Lives = 3 };
```

`ResourceValue` gives a reference to the value itself, not a copy. The value stays in one place in memory until the resource is removed: spawning entities and adding or removing other resources don't move it.

Stop in the editor puts resources back to their values at Play.

## Project settings declared in code

A struct marked `[ProjectSettings]` becomes a page in **Edit ▸ Project Settings**, a file under `settings`, and a resource every world has from the start:

```csharp
[ProjectSettings("Difficulty")]
public partial struct DifficultySettings
{
    public int EnemyDamage = 10;
    public float SpawnEvery = 2f;
}
```

This page saves to `settings/difficulty.json`, which a built game carries. A system reads it as `Res<DifficultySettings>`, which you get with `world.Resource<DifficultySettings>()`. Other code uses `world.Settings<DifficultySettings>()`.

A struct holds only fixed-size data. For text, lists and classes of your own, mark a class instead. Only C# reads it, with `world.Settings<ShopSettings>()`, not systems. The class, and each class it holds, is `partial`:

```csharp
[ProjectSettings("Shop")]
public sealed partial class ShopSettings
{
    public List<ShopItem> Items { get; set; } = [];
    public bool ShowPrices { get; set; } = true;
}

public sealed partial class ShopItem
{
    public string Name { get; set; } = "";
    public int Price { get; set; }
}
```

On the page, each item of a list folds open to its fields. Drag an item's handle to move it, click its cross to remove it, and click **Add** to add one at the end.

Attributes check a class's values as you edit them:

| Attribute | Asks for |
|---|---|
| `[Required]` | Text that isn't blank, a class that's there, or a list with an item. |
| `[Unique]` | No two items of a list with the same value: on a field of the items, or on a list of values. |
| `[Pattern("^[a-z_]+$")]` | Text that matches the regular expression. |
| `[Range(0, 10)]` | A number within the range. |

A problem shows in red beside its field, and Play and Build wait until there are none. For anything else, derive a class from `SettingsRules<T>` in the same project. The editor runs it each time the file changes, and a built game never does:

```csharp
public sealed class ShopRules : SettingsRules<ShopSettings>
{
    public override void Check(ShopSettings settings, SettingsProblems problems)
    {
        foreach (ShopItem item in settings.Items.Where(item => item.Price > 1000))
        {
            problems.Add(item, nameof(ShopItem.Price), "No item costs more than 1000.");
        }
    }
}
```

A list can also give your code keys, as input actions do. Mark the list `[Keys]` with the name of the class of keys and the type each key is, and mark the field of its items that names each key `[KeyName]`:

```csharp
[ProjectSettings("Shop")]
public sealed partial class ShopSettings
{
    [Keys("ShopItems", typeof(ShopItemKey))]
    public List<ShopItem> Items { get; set; } = [];
}

public sealed partial class ShopItem
{
    [KeyName] public string Name { get; set; } = "";
    public int Price { get; set; }
}

public readonly record struct ShopItemKey(string Name);
```

Your code then names an item by its key, such as `ShopItems.Sword`, so a typo fails the build. `ShopItems.All` lists every key. The keys change as you edit the list. A key's name is required, unique and a valid C# name, and the page says where one isn't.

A field of a key type picks one of those keys. The page shows a dropdown of the list's names, and the file keeps the chosen name. The page also flags a blank key, or a name the list no longer has. This works for keys from other settings and from packages too, such as Purchases' `ProductKey`:

```csharp
[ProjectSettings("Daily Deal")]
public sealed partial class DailyDealSettings
{
    public ShopItemKey Item { get; set; }
    public List<ProductKey> Featured { get; set; } = [];
}
```

A key that may be left out is a nullable field, such as `public ShopItemKey? Bonus { get; set; }`. Its dropdown starts with **None**, the page flags no blank, and your code reads `null` for none.

To list a page under another, give it a `Parent`: other settings, from your game or from a package it uses. The page's file then starts with its parent's, as `settings/shop-prices.json`:

```csharp
[ProjectSettings("Prices", Parent = typeof(ShopSettings))]
public sealed partial class PriceSettings
{
    public double Tax { get; set; }
}
```

Click the arrow beside a page to fold the pages under it. To group pages that need no settings of their own, give them an empty class as their parent; clicking it folds its pages. Pages under different parents can have the same title. A `Parent` that isn't settings, or a chain of parents that comes back to the page, fails the build.

## Data assets declared in code

A struct marked `[DataAsset]` is a kind of asset file that you create in the Project panel and edit in the Inspector:

```csharp
[DataAsset("Weapon", Menu = "Combat")]
public partial struct Weapon
{
    [Range(0, 100)] public int Damage = 10;
    public float Cooldown = 0.5f;
}
```

**Create ▸ Combat ▸ Weapon** makes a `.asset` file. A component names one with an `AssetRef<Weapon>` field, and a system reads it with `context.Assets.Data(wielder.Held)`.

Tick a data asset **Addressable** to read it from code by its key, typed by its kind: `context.Assets.Data(Addresses.Items.Sword)` gives a `Weapon`. A package's importer can make data assets too, such as one for each row of a spreadsheet (see [Importers of files](../packages/making.md#importers-of-files)).

## Code that is not a system

A system runs once a frame and returns, so it can't wait. For work that takes time, such as a download, use a flow, a plugin hook or a service. They run on the engine thread between frames.

A **flow** is an async method the schedule starts once the game has started:

```csharp
schedule.AddFlow("Moons", static async flow =>
{
    await flow.Seconds(4f);   // the game's time: none passes while it is paused
    SceneId moons = flow.Scenes.Load(Addresses.Scenes.Moons, SceneMode.Additive);
    await flow.Loaded(moons);
});
```

A flow waits with `NextFrame`, `Seconds`, `Until`, `Loaded` and `Unloaded`. Code after an `await` runs on the engine thread. Waiting for a task with `.Result` or `.Wait()` freezes the game, so it's build error `ABYSS044`.

A plugin can also implement hooks. `BeforeFirstScene` runs before the first scene opens and can pick it, `Started` runs once it's open, and `Stopping` runs as the game stops. See [A game's start, flows and services](../scripting/lifecycle.md).

**Services** hold objects that aren't ECS data, such as an `HttpClient`, one of each type:

```csharp
schedule.World.Services.Add(new HttpClient());
HttpClient http = context.Services.Get<HttpClient>();   // from a system, a flow or a hook
```

## Changing code while the editor is open

Save your C# and switch back to the editor, or press Ctrl+R (**File ▸ Refresh**). The editor builds and reloads your scripts, and keeps the scene as it was. Every Play loads your C# fresh, so static fields start at their initializers. Your game's Rust is loaded only when the editor starts (see [Rust in a game](rust.md)).

## In the Scripting API

- [AbyssComponentAttribute](../../api/abyss.core.abysscomponentattribute.md) and [AbyssSystemAttribute](../../api/abyss.core.abysssystemattribute.md): a component and a system declared.
- [IPlugin](../../api/abyss.core.iplugin.md), [ExecuteAlwaysAttribute](../../api/abyss.core.executealwaysattribute.md) and [EditorOnlyAttribute](../../api/abyss.core.editoronlyattribute.md): what adds systems, and when they run.
- [Flow](../../api/abyss.core.flow.md): code that waits across frames.

## See also

- [Entities, components and systems](ecs.md)
- [Systems and schedules](../scripting/systems.md)
- [A game's start, flows and services](../scripting/lifecycle.md)
- [Rust in a game](rust.md)
- [Assets, identities and addresses](assets.md)
