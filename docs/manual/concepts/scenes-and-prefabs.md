# Scenes and prefabs

A scene is a file of entities that the editor opens and your game loads. A prefab is a group of entities you save once and place as often as you like. Each placed copy, an **instance**, follows the prefab when it changes.

## Scenes

A scene is a `.scene` file in `assets/`. It lists entities with their names, parents, transforms and component values. The file is JSON, so you can diff and merge it in version control.

### What a scene saves, and what it leaves out

A scene leaves out fields at their default value, so a field that was left out follows its default. If you change a field's starting value in code, every scene that left it out changes too. To save every field of a component, such as balance data, add `[SerializeAllFields]` in C# or `#[reflect(SerializeAllFields)]` in Rust. To do it for every component, set this in the project file:

```xml
<AbyssForceSerializeAllFields>true</AbyssForceSerializeAllFields>
```

An enum is saved by its value's name, `"Kinematic"`, or a `[Flags]` enum's names together, `"Bold, Italic"`. A value with no name is saved as its number, and numbers still load.

When you rename a field, a component or an enum's value, put `[FormerlySerializedAs("OldName")]` on it, so older files keep their values.

A scene doesn't save entities in no scene, which the Hierarchy lists under **Outside Scenes**, or changes made while the game plays.

### Make, open and save scenes

- **File ▸ New Scene...** (Ctrl+N) makes a scene from the **Basic**, **2D** or **Empty** template.
- **File ▸ Open Scene...** (Ctrl+O) opens a scene in place of the open one. You can also double-click a `.scene` file.
- **File ▸ Save Scene** (Ctrl+S) and **File ▸ Save Scene As...** (Ctrl+Shift+S) save it.
- To make a scene in a folder, click **+** in the Project panel and choose **Scene**.
 The editor edits one scene at a time. While the game plays, each scene it loads gets its own band in the Hierarchy.

### Backups

The editor backs up the open scene's unsaved changes after ten minutes of edits, and when you press Play. When you open a scene that has a newer backup, the editor asks whether to **Restore** it or **Open Saved**. A restored backup is unsaved, so press Ctrl+S to keep it. To change when backups are made, set **Backups** under **Scenes** in **Edit ▸ Preferences…**.

## Load scenes while the game plays

Load scenes through `context.Scenes` in a system, or `flow.Scenes` in a flow. `Load` returns a `SceneId` right away, and the scene is built over several frames. Nothing of it shows until it's complete.

```csharp
SceneId level = context.Scenes.Load(Addresses.Scenes.Level);
SceneId moons = context.Scenes.Load(Addresses.Scenes.Moons, SceneMode.Additive);
float progress = context.Scenes.ProgressOf(level);   // 0 to 1, for a loading bar
context.Scenes.Unload(moons);
```

`Addresses.Scenes.Level` is the key for an addressable scene (see [Addresses and labels](assets.md#addresses-and-labels)). A component can also name a scene with a `SceneRef` field, a slot in the Inspector you drop a scene on, and load it with `context.Scenes.Load(door.Next)`. A build packs a scene a field names, ticked in Build Settings or not. The game opens the first scene ticked in **File ▸ Build Settings...** when it starts.

| Option | Description |
| --- | --- |
| `SceneMode.Single` | The default. Unloads the other scenes once the new one is shown. Entities in no scene stay. |
| `SceneMode.Additive` | Keeps the other scenes. |
| `hold: true` | Keeps the built scene hidden, in the `Ready` state, until you call `Activate`, such as for a loading screen that waits for a key press. |
| `pace: ScenePace.Gradual` | Shows a large scene 64 entities at a time, within the frame budget. |

A held scene waits in a flow like this:

```csharp
SceneId next = flow.Scenes.Load(Addresses.Scenes.Level2, hold: true);
if (await flow.Loaded(next) == SceneState.Ready)
{
    flow.Scenes.Activate(next);   // once the player is ready
}
```

### Entities and scenes in code

What your code spawns, including prefab instances, is in no scene unless you say so, and unloading a scene doesn't remove it. To spawn into a scene, pass it to `context.Commands.Spawn(archetype, count, scene)`. To move a top entity into one, call `context.Commands.MoveToScene(entity, scene)`. The system declares `AndSetScene` in its structural access. A child is in its parent's scene.

## Prefabs

A prefab is a `.prefab` file with one top entity and everything under it. You place instances of it in scenes and in other prefabs. When the prefab changes, every instance is built again with the change, and keeps its own changes.

### Make a prefab and place instances

1. Drag an entity from the Hierarchy onto a folder in the Project panel. The entity and everything under it become a prefab, and an instance takes the entity's place.
2. To place another instance, drag the prefab from the Project panel onto a Hierarchy row, below the rows, or onto the Scene panel.

### Edit a prefab on its own

1. Double-click a prefab in the Project panel, or click **Open** on an instance's **Prefab** row in the Inspector. The scene is set aside with its changes, and the Hierarchy shows the prefab's entities.
2. Make your changes.
3. Press Ctrl+S to save the prefab. Every instance updates.

The top entity's Transform stays as it is, because each instance places it. During Play, instances wait until Stop to update.

### Overrides

A change an instance makes to its prefab is an **override**, marked in teal in the Inspector. Here, the prefab is `Chest` and the component is a Point Light:

| Override | How it's marked | What you can do |
| --- | --- | --- |
| A changed field | A teal dot after its name | Click the dot for **Revert to Chest** or **Apply to Chest**. |
| An added component | A teal **+** before its name | Right-click its header for **Revert: Remove Point Light** or **Apply to Chest**. |
| A removed component | A dimmed header with its name struck through | Right-click its header for **Revert: Put Back Point Light**. |
| An added entity | A plain Hierarchy row | Use **Apply** or **Revert** on its **Prefab** row. |

**Overrides ▾** on the **Prefab** row lists every override, with **Revert All** and **Apply All**. You can't apply or revert while the game plays.

### Variants

A **variant** is a prefab based on another, with changes. It follows its base wherever it changes nothing. To make one, right-click a prefab or a model and choose **New Prefab Variant**. When you apply an override on an instance of a variant, you pick which prefab it goes to, such as **Apply to Red Chest** or **Apply to Chest**.

### Nested instances and unpacking

A prefab can hold instances of other prefabs, and a change to the inner prefab reaches every prefab that holds it. A field that names another entity of the prefab names that part of its own instance (see [References in components](assets.md#references-in-components)).

To turn an instance into the scene's own entities, right-click it and choose **Prefab ▸ Unpack**. Instances nested in it stay instances. **Unpack Completely** unpacks those too.

## Models are prefabs

When the editor imports a model, it makes a prefab from it, with an entity for each node in the file. Importing the model again keeps the overrides on its instances. A model's prefab is read-only. To change it, edit its import settings (see [Models](assets.md#models)) or make a variant of it.

## Instance prefabs from code

Load a prefab once, by a [`PrefabRef` field](assets.md#references-in-components) or by its key. Keep its `PrefabId` in a component or a resource, and make instances with the system's command buffer:

```csharp
PrefabId enemy = context.Assets.LoadPrefab(spawner.Enemy);   // or by key: LoadPrefab(Addresses.Enemy)
ulong made = context.Commands.Instantiate(enemy, position, rotation);
ulong held = context.Commands.Instantiate(enemy, Vector3.Zero, Quaternion.Identity, parent: hand);
context.Commands.Despawn(made);    // all of the instance
context.Assets.Release(enemy);     // gives back one load
```

`Instantiate` returns the instance's top entity right away, and builds the instance once the prefab has loaded. The position and rotation are relative to the parent. Pass `scene:` to put the instance in a scene. The system declares `AndInstantiate` in its structural access. Code that runs between frames, such as a flow, calls `world.Instantiate`.

## In the Scripting API

- [SceneAccess](../../api/abyss.core.sceneaccess.md): scenes loaded, held, shown and unloaded from a system.
- [SceneMode](../../api/abyss.core.scenemode.md), [ScenePace](../../api/abyss.core.scenepace.md) and [SceneState](../../api/abyss.core.scenestate.md): how a scene comes and goes, and where it is.
- [PrefabRef](../../api/abyss.core.prefabref.md) and [PrefabId](../../api/abyss.core.prefabid.md): a prefab named by a field, and one loaded.

## See also

- [Entities, components and systems](ecs.md)
- [Assets, identities and addresses](assets.md)
- [The Hierarchy](../editor/hierarchy.md)
- [Build and run your game](../getting-started/build.md)
