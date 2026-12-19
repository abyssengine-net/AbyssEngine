---
name: abyss-editing-scenes
description: "Read and edit AbyssEngine scene and prefab files by hand, the JSON in a game's assets/**/*.scene and *.prefab, which starts with an abyssScene version. Use when asked to add, change, move or delete entities or components in a scene file, set component fields, fix asset or prefab references, place a prefab instance, write prefab overrides, removed components or variants, resolve a merge conflict in a .scene or .prefab, or explain what such a file holds. Covers the format (assets list, entities, parent positions, transform, components by name, enums, entity and asset references, ids, version 14), the .abyss sidecar that holds a file's identity, changing the open scene through the editor's MCP tools instead, keeping the editor from writing over a hand edit, and validating the result. Keywords: AbyssEngine, Abyss Engine, .scene, .prefab, scene file, prefab file, JSON, entity, component, prefab instance, override, variant, nested prefab, sidecar, guid, edit by hand, Bevy, C#."
license: MIT OR Apache-2.0
---

# Editing AbyssEngine scenes and prefabs by hand

A `.scene` and a `.prefab` are the same JSON document: a version, the assets its entities use, and the entities. The editor writes them; the engine reads them strictly, refusing a malformed file outright and noting, without failing, what it cannot honor. The format in full, with every key, value form and message, is in [references/scene-format.md](references/scene-format.md). Read it before writing more than a field value.

## Through the editor, by hand, or by the user

While the editor has the game open and its MCP server `abyss` (named in `.mcp.json`) is connected, change the open scene, or the prefab open on its own, through the server's tools rather than its file:

- `editor_state` says what is open by its `kind`: a `scene`, or a `prefab`, `ui document` or `model` open on its own in its place. The tools only read the last two.
- `hierarchy` and `inspect` give each entity's id and its components' values, written as the file writes them; `components` lists what `add_component` can add.
- `set_field`, `add_component` and `remove_component` change components. Fields are given as the file writes them: `{"intensity": 2000}`, an enum or a color copied from `inspect`, a file by its path under `assets/`, another entity by its id from `hierarchy`.
- `create_entity` makes what the **Entity** menu makes, by its path such as `3D Object/Cube`, or an instance of a prefab or a model; `delete_entities`, `rename_entity` and `move_entity` do what the Hierarchy does.
- `save_scene` writes the file; `open_scene` opens another scene once the open one has no unsaved changes.

Each change is one step of the editor's undo, the editor never writes over it, and ids, asset keys and sidecars are the editor's to keep. A refusal says why: answer it, or tell the user what the editor needs from them. Changes made while the game plays are undone at Stop.

Edit the file when the editor is not open on the game, and when the change is mechanical and exact across files the editor doesn't have open: one field across many entities or files, entities placed from numbers or data, a path fixed after a file moved outside the editor, a merge conflict, or a review of a diff.

Leave these to the editor, or ask the user to do them there:

- making a prefab or a variant from an instance, Apply and Revert of overrides, Unpack;
- an override on a part of an instance nested inside the prefab, named by an id the editor computes;
- a model's prefab, which its import makes in `cache/`: change it in the model's import settings or make a variant;
- renaming a C# component: rename its script in the Project panel, which rewrites every scene and prefab, or add `[FormerlySerializedAs]` to the struct;
- a component whose field names you cannot find in code or in a file that holds it: the Inspector's Debug view shows the names the code gives them.

## Before you edit

1. **Keep the editor from writing over you.** The editor does not read a `.scene` again when it changes on disk. The open scene stays as it was in memory, and its next save, Ctrl+S or **Save** when it asks about unsaved changes, writes that over your edit. A `*` after the scene's name means unsaved changes; with the editor's MCP server `abyss` connected, `editor_state` says which scene is open and whether it has unsaved changes. Ask the user to save or discard them first, or edit a scene that is not open; afterwards the scene must be opened again to see the edit. The same goes for a prefab open on its own (Prefab Mode). A `.prefab` that is not open on its own is safe: when it changes on disk, the open scene's instances of it are built again, after Stop while the game plays.
2. **Read the whole file**, and each prefab it places, from the `path` in its `assets` entry. Ids, parent positions and asset keys are all cross-references inside the file.
3. **Take names from code or from files the editor wrote**, never guess. A game's or package's C# component is its full name, `MyGame.Swing`, with fields as declared; Bevy's, the engine's and any Rust component go by their short name, `DirectionalLight`, and Bevy's fields are snake_case. Copy the shape of an enum, a color or a reference from a file that already holds one.

## Rules

- **Keep `abyssScene` at 1.** The reader takes version 1 alone and refuses any other.
- **A component with one unnamed field is written as its value**: `"Text": "Play"`, `"UiClasses": "button primary"`, `"SliderValue": 0.5`. These are Rust tuple structs, whose field is `0`. When the value is itself an object, a color or a reference, keep the field: `"BackgroundColor": { "0": { "Srgba": { ... } } }`.
- **Ids are unique and permanent.** A new entity, or an entity added inside an instance, gets a new random id from 1 to 2^48 − 1: `python -c "import random; print(random.randrange(1, 1 << 48))"`, or `Get-Random -Minimum 1 -Maximum 281474976710656` in PowerShell. Never change or reuse an id: overrides in other files and `{"entity": id}` fields name entities by it. A copied entity block needs a new id.
- **An entity's `parent` is a position in `entities`, from 0.** Append new entities at the end. Removing or inserting one moves every position after it: fix them all, and remove or move its children.
- **An override's `parent` is an id**, not a position.
- **Every key an entity names is in `assets`**: its `mesh`, `material` and `prefab`, and those of its overrides. An entity's mesh or material key with no entry draws nothing, and nothing says so. Give an entity both a mesh and a material, or neither.
- **A prefab has exactly one root**, one entity with no `parent`.
- **Write what differs.** A field left out starts as the component starts it; a Transform's left out are at the origin, unturned, at scale 1.
- **Follow the editor's layout** to keep the next save's diff small: two-space indents, LF line endings, keys in the editor's order, components in name order, no newline at the end. Its next save may still reorder, add `guid`s, drop unused assets and default values, and change the version.
- **Sidecars.** A new `.scene` or `.prefab` needs none: the editor writes `<file>.abyss`, with a new identity, when it next scans the project. Never copy a sidecar for another file: two files with one identity, and the scan gives one of them a new one, so references may follow the wrong file. To place a prefab, copy its `guid` exactly from its sidecar, or leave `guid` out and give its `path`.
- **Never edit** `cache/`, a built game's `.abyscene` images, or the `guid` in a sidecar.
- **A new scene ships once it is ticked** under **Scenes In Build** in **File ▸ Build Settings...**; a prefab ships when a scene, a `PrefabRef` field or an address reaches it.

## Validate

1. Parse the file as JSON.
2. Check what the reader refuses: any version but 1; every `parent` in range and no chain that loops; an `id` on every override; a `parent` on every override with `prefab`; a `path` on every `image` entry, a `path` or `guid` on every `prefab` entry; no `Transform` or `Visibility` under `components`; whole-number ids.
3. Check what loads wrong without failing: repeated ids, keys missing from `assets`, a prefab with more than one root, override ids its prefab does not have, misspelled component or field names.
4. Open it in the editor: double-click it in the Project panel, or **File ▸ Open Scene**. Answer **Don't Save** if asked, since **Save** writes the old scene over your edit. The status line says `opened <file>: N entities`, followed by `— N notes in Logs, the first: …` when the load noted something; each note is a Warning in the Logs panel. A refused file logs `'<file>' could not be opened: <reason>` as an Error and leaves an empty scene open, which Ctrl+S would write to the file that was open before: fix the file and open it again, without saving.
5. For a prefab, look at the Logs panel as the open scene's instances rebuild: `an instance was built again of its prefab, which had changed`, or `N instances were built again...`, after any notes. An unreadable prefab rebuilds nothing and says nothing there, so if nothing changed, double-click the prefab to open it on its own and read the error.
6. While a game plays, each load logs `loaded <path>: N entities` and its notes as `<path>: <note>` under `scene`, or `<path> could not be loaded: <reason>` as an Error.

Everything the Logs panel shows is also written to a file, one per editor run, the newest five kept: `%LOCALAPPDATA%\AbyssEngine\Logs\editor-<UTC time it began>.log` on Windows, `~/Library/Logs/AbyssEngine` on macOS, `~/.local/share/AbyssEngine/Logs` on Linux. Read the newest one to see what the editor said, or call `logs` on the `abyss` server. Each line is `<UTC time> <SEVERITY> <source>: <message>`. A built game writes its own to `logs/` in the player's data folder.

The messages and their causes are listed at the end of the reference.

## Worked example

The 3D template's `assets/scenes/Main.scene` holds a camera and a light (shown in the reference). Add a crate drawn with the engine's cube and a surface of its own, turned 45 degrees about Y, carrying this game component:

```csharp
namespace MyGame;

[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swing
{
    public float Every = 4f;
}
```

Add two entries to `assets`, and append the entity to `entities`:

```json
"assets": [
  { "name": "Cube", "kind": "mesh" },
  { "name": "crate paint", "kind": "material", "color": [0.6, 0.4, 0.2, 1], "metallic": 0, "roughness": 0.8 }
],
```

```json
{
  "id": 203984711823457,
  "name": "Crate",
  "mesh": "Cube",
  "material": "crate paint",
  "transform": { "translation.x": 2, "rotation.y": 0.38268343, "rotation.w": 0.9238795 },
  "components": {
    "MyGame.Swing": { "Every": 2.5 }
  }
}
```

The rotation is a quaternion: sin(22.5°) on the Y axis's field and cos(22.5°) as `w`.

Now place `assets/prefabs/lamp.prefab`, whose sidecar `lamp.prefab.abyss` holds `"guid": "0c6e0b4f0d8e4c1a9f3b2a7d5e6f8a91"`:

```json
{
  "abyssScene": 1,
  "assets": [{ "name": "Sphere", "kind": "mesh" }, { "name": "glow", "kind": "material", "color": [1, 0.9, 0.6, 1], "metallic": 0, "roughness": 0.5, "unlit": true }],
  "entities": [
    { "id": 118094735270011, "name": "Lamp", "transform": {} },
    { "id": 61473829104655, "name": "Bulb", "parent": 0, "mesh": "Sphere", "material": "glow", "transform": { "translation.y": 1 } }
  ]
}
```

In the scene, add the prefab to `assets` and append an instance that raises the bulb and hangs a new entity under it:

```json
{ "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "0c6e0b4f0d8e4c1a9f3b2a7d5e6f8a91" }
```

```json
{
  "id": 59128374650123,
  "name": "Lamp",
  "prefab": "lamp",
  "transform": { "translation.x": -2 },
  "overrides": [
    { "id": 61473829104655, "transform": { "translation.y": 1.5 } },
    { "id": 166020345517789, "parent": 61473829104655, "name": "Moth", "transform": { "translation.z": 0.3 } }
  ]
}
```

The instance has an id of its own; its `transform` places the lamp's top. The first override has no `parent`, so it changes the prefab's entity `61473829104655`, Bulb, field by field. The second has a `parent`, the Bulb's id rather than a position, so it is an addition with a new id. To place a model instead, its `path` is the model file, its `guid` the model's sidecar's, and its entity ids are in its imported prefab in `cache/models/`.

## Manual

- [Scenes and prefabs](https://abyssengine.net/docs/manual/concepts/scenes-and-prefabs): what a scene saves and leaves out, prefabs, overrides, variants, nesting, models as prefabs
- [Assets, identities and addresses](https://abyssengine.net/docs/manual/concepts/assets): sidecars and identities, moving files, references in components (`PrefabRef`, `EntityRef`, `AssetRef`, `FileRef`)
- [C# in a game](https://abyssengine.net/docs/manual/concepts/csharp): declaring a component, its name and the field types a scene saves
- [Rust in a game](https://abyssengine.net/docs/manual/concepts/rust): Rust components, found by name in scene files
- [Transforms and parents](https://abyssengine.net/docs/manual/scripting/transforms): what a Transform's fields mean
- [Lists](https://abyssengine.net/docs/manual/scripting/lists): list components
- [Meshes and materials](https://abyssengine.net/docs/manual/graphics/meshes-and-materials): the engine's shapes and how a scene keeps what an entity is drawn with
- [Models](https://abyssengine.net/docs/manual/graphics/models): how a model's prefab is made on import
- [The Inspector](https://abyssengine.net/docs/manual/editor/inspector): the Debug view, which shows components and fields under the code's names
- [The Project panel](https://abyssengine.net/docs/manual/editor/project-panel): renaming a script renames its component in every scene and prefab
- [Version Control](https://abyssengine.net/docs/manual/editor/version-control): sidecars committed with their files
- [The editor's windows](https://abyssengine.net/docs/manual/getting-started/editor): the Logs panel
- [AI agents](https://abyssengine.net/docs/manual/editor/ai-agents): the editor's tools for agents: the open scene, its entities as loaded, the log
- [Build and run your game](https://abyssengine.net/docs/manual/getting-started/build): Scenes In Build, and a build that stops on a file it cannot read
