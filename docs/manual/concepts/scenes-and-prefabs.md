# Scenes and prefabs

A scene is a file of entities that the editor opens and your game loads. A prefab is a group of entities you save once and place as often as you like. Each placed copy, an **instance**, follows the prefab when it changes.

## Scenes

A scene is a `.scene` file in `assets/`. It lists entities with their names, parents, transforms and component values. If entities and components are new to you, read [Entities, components and systems](ecs.md) first.

The file is JSON, so you can diff and merge it in version control. Files the scene uses are written by path and identity (see [Assets, identities and addresses](assets.md)).

```json
{
  "abyssScene": 9,
  "assets": [],
  "entities": [
    { "id": 50975798895298, "name": "Orbits", "transform": {} },
    {
      "id": 184758235794091,
      "name": "Pyramid 1",
      "parent": 0,
      "transform": { "translation.x": 1.8 },
      "components": {
        "Abyss.Orbit.Wobble": { "Height": 0.25, "Speed": 2 }
      }
    }
  ]
}
```

`parent` is the parent's position in the list. `id` is the entity's identity in the scene, and stays the same each time you save.

A component with one unnamed field, such as `Text` or `UiClasses`, is written as its value: `"Text": "Play"`. If that value is an object, such as a color, it keeps the field's name, `"0"`.

### What a scene saves, and what it leaves out

A scene leaves out what a load brings back by itself, such as fields at their default value and values the engine calculates, like a camera's aspect ratio. So a field that was left out follows its default. If you change a field's starting value in code, every scene that left it out changes too.

To save every field of a component, such as balance data, add `[SerializeAllFields]` in C# or `#[reflect(SerializeAllFields)]` in Rust. To do it for every component, set this in the project file:

```xml
<AbyssForceSerializeAllFields>true</AbyssForceSerializeAllFields>
```

When you rename a field or a component, add `[FormerlySerializedAs]` with the old name, so older files keep their values:

```csharp
[AbyssComponent]
[FormerlySerializedAs("Hitpoints")]
public partial struct Health
{
    [FormerlySerializedAs("Hp")]
    public int Current;
}
```

A mesh your code made is saved by the name you give it with `world.NameMesh`. A scene doesn't save:

- Entities in no scene, which the Hierarchy lists under **Outside Scenes**.
- Changes made while the game plays. Stop puts the scene back as it was at Play.
- Edits to a material file, which go to the `.mat` file as you make them.

### Make, open and save scenes

| Command | Shortcut | Description |
| --- | --- | --- |
| **File ▸ New Scene...** | Ctrl+N | Makes a scene from a template: **Basic** (a Main Camera and a Directional Light), **2D** (a 2D Main Camera) or **Empty**. |
| **File ▸ Open Scene...** | Ctrl+O | Opens a scene in place of the open one. You can also double-click a `.scene` file. |
| **File ▸ Save Scene** | Ctrl+S | Saves the scene. A new scene is **Untitled** until you save it. |
| **File ▸ Save Scene As...** | Ctrl+Shift+S | Saves the scene to another file. |

To make a scene in a folder, click **+** in the Project panel and choose **Scene**, or right-click the folder and choose **New Scene**.

A scene with unsaved changes has `*` after its name. Before you make a new scene, open another or quit, the editor asks whether to save.

When another program changes the open scene's file, as a pull does, the editor opens it again. If you have unsaved changes, it asks first. **Keep Mine** keeps your version, and **Reload** drops your changes.

The editor edits one scene at a time. While the game plays, each scene it loads gets its own band in the Hierarchy, with **Unload Scene** in its **⋮** menu.

### Backups

The editor backs up the open scene's unsaved changes after ten minutes of edits, and when you press Play. Backups go in `cache/backups`. Saving the scene deletes its backup.

When you open a scene that has a newer backup, such as after a crash, the editor asks whether to **Restore** it or **Open Saved**. A restored backup is unsaved, so press Ctrl+S to keep it. Untitled scenes are backed up too, and offered when the editor starts.

To change when backups are made, set **Backups** under **Scenes** in **Edit ▸ Preferences…** to **Every 10 Minutes and at Play** (the default), **Every 10 Minutes** or **Off**.

## Load scenes while the game plays

Load scenes through `context.Scenes` in a system, or `flow.Scenes` in a flow. `Load` returns a `SceneId` right away, and the scene is built over several frames, within 4 ms a frame (`world.SceneLoader.Budget`). Nothing of it shows until it's complete.

```csharp
// In a system:
SceneId level = context.Scenes.Load(Addresses.Scenes.Level);                       // the others go once it is shown
SceneId moons = context.Scenes.Load(Addresses.Scenes.Moons, SceneMode.Additive);   // shown beside the scenes there

float progress = context.Scenes.ProgressOf(level);     // 0 to 1, for a loading bar
if (context.Scenes.StateOf(moons) == SceneState.Active) { /* all of it is there */ }

context.Scenes.Unload(moons);
```

`Addresses.Scenes.Level` is the key for an addressable scene (see [Addresses and labels](assets.md#addresses-and-labels)). The game opens the first scene ticked in **File ▸ Build Settings...** when it starts (see [Build and run your game](../getting-started/build.md)).

`SceneMode.Single`, the default, unloads the other scenes once the new one is shown. Entities in no scene stay. `SceneMode.Additive` keeps the other scenes. A load that fails is logged under `scene`.

### Hold a scene until the player is ready

Pass `hold: true` to keep a built scene hidden, in the `Ready` state, until you call `Activate`. Use it for a loading screen that waits for a key press. In a flow, `await flow.Loaded(scene)` returns `Active`, `Ready` for a held scene, or `None` if the load failed. See [C# in a game](csharp.md) for flows.

```csharp
schedule.AddFlow("Next level", async flow =>
{
    SceneId next = flow.Scenes.Load(Addresses.Scenes.Level2, hold: true);
    if (await flow.Loaded(next) == SceneState.Ready)
    {
        // Built but not shown: wait for the player here, then show it.
        flow.Scenes.Activate(next);
    }
});
```

### Large scenes, a few entities at a time

Showing a scene takes about a millisecond for every 10,000 entities. For a scene big enough to notice, use `ScenePace.Gradual`, which shows it 64 entities at a time within the frame budget. The scene stays `Loading` until all of it is shown.

```csharp
SceneId city = context.Scenes.Load(Addresses.Scenes.City, pace: ScenePace.Gradual);
context.Scenes.Unload(city, ScenePace.Gradual);
```

A gradual unload leaves the scene visible as it goes, so set `Visibility` to `Hidden` on its top entities to hide it right away.

### Entities and scenes in code

What your code spawns, including prefab instances, is in no scene unless you say so, and unloading a scene doesn't remove it. To spawn into a scene, pass it to `context.Commands.Spawn(archetype, count, scene)`. To move a top entity into one, call `context.Commands.MoveToScene(entity, scene)`. The system declares `AndSetScene` in its structural access. A child is in its parent's scene.

## Prefabs

A prefab is a `.prefab` file with one top entity and everything under it. You place instances of it in scenes and in other prefabs. When the prefab changes, every instance is built again with the change, and keeps its own changes. Prefabs show in teal in the Project panel and the Hierarchy.

### Make a prefab and place instances

To make a prefab, drag an entity from the Hierarchy onto a folder in the Project panel. The entity and everything under it become a prefab named after it, and an instance takes the entity's place.

To place an instance, drag a prefab from the Project panel:

- Onto a Hierarchy row, to put it under that row.
- Below the rows, to put it at the top.
- Onto the Scene panel, to put it on whatever is under the pointer.

You can also right-click the prefab and choose **Instance in Scene**.

### Edit a prefab on its own

Double-click a prefab in the Project panel, click **Open** on an instance's **Prefab** row in the Inspector, or right-click an instance and choose **Prefab ▸ Open Prefab**. The scene is set aside with its changes and undo history, and the Hierarchy shows the prefab's entities.

Press Ctrl+S to save the prefab, and every instance updates. The top entity's Transform stays as it is, because each instance places it. During Play, instances wait until Stop to update.

### Overrides

A change an instance makes to its prefab is an **override**, marked in teal in the Inspector. Here, the prefab is `Chest` and the component is a Point Light:

| Override | How it's marked | What you can do |
| --- | --- | --- |
| A changed field | A teal dot after its name | Click the dot for **Revert to Chest** or **Apply to Chest**. |
| An added component | A teal **+** before its name | Right-click its header for **Revert: Remove Point Light** or **Apply to Chest**. |
| A removed component | A dimmed header with its name struck through | Right-click its header for **Revert: Put Back Point Light**. |
| An added entity | A plain Hierarchy row | Use **Apply** or **Revert** on its **Prefab** row. |

**Overrides ▾** on the **Prefab** row lists every override, with **Revert All** and **Apply All** at the bottom. Apply writes into the prefab file, and every instance updates. The instance's own position isn't an override. You can't apply or revert while the game plays.

### Variants

A **variant** is a prefab based on another, with changes. It follows its base wherever it changes nothing. To make one, right-click a prefab or a model and choose **New Prefab Variant**.

When you drop an instance onto a Project folder, the editor asks whether to make a **Variant**, which keeps the instance's changes, or an **Original**.

Variants can have variants. When you apply an override on an instance of one, you pick which prefab it goes to, such as **Apply to Red Chest** or **Apply to Chest**.

### Nested instances and unpacking

A prefab can hold instances of other prefabs, and a change to the inner prefab reaches every prefab that holds it. A field that names another entity of the prefab names that part of its own instance (see [EntityRef](assets.md#entityref)).

To turn an instance into the scene's own entities, right-click it and choose **Prefab ▸ Unpack**. Instances nested in it stay instances. **Unpack Completely** unpacks those too.

## Models are prefabs

When the editor imports a model, it makes a prefab from it, with an entity for each node in the file. A file with several nodes at its top, or with **Preserve Hierarchy** ticked, gets a root named after the file. Importing the model again keeps the overrides on its instances.

A model's prefab is read-only. To change it, edit its import settings (see [Models](assets.md#models)) or make a variant of it.

## Instance prefabs from code

A `PrefabRef` field shows a slot in the Inspector that takes a prefab or a model. The build packs the prefab it names.

```csharp
[AbyssComponent]
public partial struct Spawner
{
    public float Every;
    public PrefabRef Enemy;   // a slot in the Inspector
}
```

Load a prefab once, keep its `PrefabId` in a component or a resource, and make instances with the system's command buffer:

```csharp
PrefabId enemy = context.Assets.LoadPrefab(spawner.Enemy);   // or by key: LoadPrefab(Addresses.Enemy)
if (context.Assets.StateOf(enemy) == AssetState.Loaded) { /* drawn whole from its first frame */ }

ulong made = context.Commands.Instantiate(enemy, position, rotation);   // in no scene, until despawned
ulong held = context.Commands.Instantiate(enemy, Vector3.Zero, Quaternion.Identity, parent: hand);
context.Commands.Despawn(made);    // all of the instance
context.Assets.Release(enemy);     // gives back one load
```

`Instantiate` returns the instance's top entity right away, and builds the instance once the prefab has loaded. The position and rotation are relative to the parent, and the scale is the prefab's. Pass `scene:` to put the instance in a scene. The system declares `AndInstantiate` in its structural access. Code that runs between frames, such as a flow, calls `world.Instantiate`.

Loads are counted, and `Release` gives one load back. The prefab unloads once no load, entity or waiting instance holds it. In the editor, Stop releases everything the game loaded.

## Notes

- If an instance's prefab is missing or can't be read, the instance stays as one entity with its changes, and the **Logs** panel says why. Saving the scene keeps the link, so the instance is built again once the prefab is back.
- A built game loads each scene from an `.abyscene` file that the build writes. You keep editing the `.scene`.

## In the Scripting API

- [SceneAccess](../../api/abyss.core.sceneaccess.md): scenes loaded, held, shown and unloaded from a system.
- [SceneMode](../../api/abyss.core.scenemode.md), [ScenePace](../../api/abyss.core.scenepace.md) and [SceneState](../../api/abyss.core.scenestate.md): how a scene comes and goes, and where it is.
- [SceneLoader](../../api/abyss.core.scenes.sceneloader.md): what loads scenes a slice at a time, and its `Budget`.
- [PrefabRef](../../api/abyss.core.prefabref.md) and [PrefabId](../../api/abyss.core.prefabid.md): a prefab named by a field, and one loaded.

## See also

- [Entities, components and systems](ecs.md)
- [Assets, identities and addresses](assets.md)
- [The Hierarchy](../editor/hierarchy.md)
- [Build and run your game](../getting-started/build.md)
