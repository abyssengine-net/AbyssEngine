# The scene and prefab format

A `.scene` and a `.prefab` hold the same JSON document; a UI document (`.ui`) does too. Keys are case-sensitive. Paths are relative to the game's `assets/` folder, with forward slashes. Every example below is from a file the engine ships or from its tests.

## Contents

- [The file](#the-file)
- [Top-level keys](#top-level-keys)
- [Versions](#versions)
- [Assets](#assets)
- [Entities](#entities)
- [Components](#components)
- [What a file leaves out](#what-a-file-leaves-out)
- [Prefabs and instances](#prefabs-and-instances)
- [Ids](#ids)
- [Sidecars](#sidecars)
- [What the reader refuses](#what-the-reader-refuses)
- [Notes a load writes](#notes-a-load-writes)

## The file

- One JSON object, UTF-8.
- The editor writes two-space indents, `\n` line endings, no newline at the end, and non-ASCII text and paths as they are, not escaped. The reader takes any layout, one entity per line included.
- Whole numbers are written as digits and read back exactly, all 64 bits. Ids are read as whole numbers and never rounded.
- The reader reads only the keys listed here and ignores any other; the next save drops them.

## Top-level keys

| Key | Holds |
| --- | --- |
| `abyssScene` | Required. The format version, a number. |
| `assets` | Array of [asset entries](#assets). Optional to the reader; the editor always writes it, `[]` when empty. |
| `entities` | Array of [entities](#entities), in file order. |
| `ui` | `{ "class": "Inventory" }`: only in a UI document, the class a build makes of it. Never in a scene or a prefab. |

The smallest scene, the 3D template's `Main.scene`:

```json
{
  "abyssScene": 1,
  "assets": [],
  "entities": [
    {
      "id": 175867709211908,
      "name": "Main Camera",
      "transform": {
        "translation.y": 1,
        "translation.z": 10
      },
      "components": {
        "Camera3d": {},
        "AudioListener": {}
      }
    },
    {
      "id": 82939100300890,
      "name": "Directional Light",
      "transform": {
        "translation.y": 3,
        "rotation.x": -0.4082179,
        "rotation.y": 0.23456971,
        "rotation.z": 0.10938165,
        "rotation.w": 0.87542605
      },
      "components": {
        "DirectionalLight": {
          "shadow_maps_enabled": 1
        }
      }
    }
  ]
}
```

## Versions

This build reads version 1 alone and refuses any other, older or newer. The editor writes 1. Write `"abyssScene": 1` in a file you make by hand.

## Assets

Everything an entity is drawn with or instances is an entry in `assets`, and entities name it by its `name`.

| Key | Holds |
| --- | --- |
| `name` | Required. The key entities use. Unique in the file; the editor uses the path, a shape's name or `material0`, `material1`... |
| `kind` | Required. `image`, `material`, `mesh` or `prefab`. |
| `path` | Where the file is. A label after `#` names a piece of a file: `models/pyramid.gltf#Meshes/Pyramid`. A model's pieces are named by the names in its file: `Meshes/<mesh>` (`Meshes/<mesh>/<material>` for each part of a mesh drawn with several materials), `Materials/<material>` and `Textures/<texture or image>`; one with no name is named by its place, `Meshes/Mesh2`, and names used twice are numbered, `Meshes/Wheel2`. A package's file is `<package id>://<path in its assets>`: `acme.demo://materials/stripes.mat`. |
| `guid` | The file's identity, 32 hex digits, from its [sidecar](#sidecars). |

When both are given, the identity wins and the path is the fallback for an identity no file has, so a wrong `guid` that another file has loads that other file. With the `guid` left out, the file is found by its path, and the editor writes the identity the next time it saves.

| Kind | Must have | What it is |
| --- | --- | --- |
| `image` | `path` | A texture a described material names by key. |
| `mesh` | `path`, or the name alone | A model's piece by its path. By its name alone, with no path, one of the engine's shapes, `Cube`, `Sphere`, `Capsule`, `Cylinder`, `Plane` or `Quad`, or a mesh the game's code named with `world.NameMesh`. |
| `material` | `path`, or numbers | A material file (`materials/test.mat`) or a model's material (`models/pyramid.gltf#Materials/Stone`) by its path; without a path, described by the keys below. |
| `prefab` | `path` or `guid` | A `.prefab`, a model (`models/fox/fox.glb`: the prefab its import makes) or a UI document. |

From the Orbit sample's scenes:

```json
"assets": [
  { "name": "Plane", "kind": "mesh" },
  { "name": "models/pyramid.gltf#Meshes/Pyramid", "kind": "mesh", "path": "models/pyramid.gltf#Meshes/Pyramid", "guid": "b612f1ee9f5e49a0b04e2e28e9f37485" },
  { "name": "models/pyramid.gltf#Textures/StoneTiles", "kind": "image", "path": "models/pyramid.gltf#Textures/StoneTiles", "guid": "b612f1ee9f5e49a0b04e2e28e9f37485" },
  { "name": "material0", "kind": "material", "color": [1, 0.40854818, 0, 1], "metallic": 0, "roughness": 0.75, "texture": "models/pyramid.gltf#Textures/StoneTiles" },
  { "name": "materials/test.mat", "kind": "material", "path": "materials/test.mat", "guid": "a52619206bb74fffb33e8d44995bc2ae" },
  { "name": "models/fox/fox.glb", "kind": "prefab", "path": "models/fox/fox.glb", "guid": "fba788ef5f244de79da49a4380a06761" }
]
```

A piece of a model shares the model's `guid`. The editor drops entries nothing in the file uses when it saves.

### A described material

Read only for a material with no `path`. Every key is optional; what is left out is the default. The editor always writes `color`, `metallic` and `roughness`, and the rest where they differ.

| Key | Value | Default |
| --- | --- | --- |
| `color` | `[red, green, blue, alpha]`, sRGB, 0 to 1; exactly four | `[1, 1, 1, 1]` |
| `emissive` | `[red, green, blue, alpha]`, sRGB, past 1 for a glow; exactly four | `[0, 0, 0, 1]` |
| `metallic` | 0 for a dielectric, 1 for a metal | 0 |
| `roughness` | 0 for a mirror, 1 for chalk | 0.5 |
| `reflectance` | number | 0.5 |
| `alphaMode` | `opaque`, `mask`, `blend`, `premultiplied`, `alphaToCoverage`, `add` or `multiply` | `opaque` |
| `alphaCutoff` | number, read by `mask` | 0.5 |
| `unlit`, `doubleSided`, `flipNormalMapY`, `vertexColors` | JSON `true`; anything else is false | false |
| `texture`, `emissiveTexture`, `metallicRoughnessTexture`, `normalMapTexture`, `occlusionTexture` | the `name` of an `image` entry in this file | none |
| `tiling`, `offset` | `[u, v]`: how many times every texture repeats, and how far it moves in whole textures; exactly two | `[1, 1]`, `[0, 0]` |
| `uv1Textures` | the textures laid by the mesh's second UV set: a list of `color`, `emissive`, `metallicRoughness`, `normal`, `occlusion` | none |

## Entities

The keys, in the order the editor writes them. All are optional; `{}` is an entity with nothing.

| Key | Holds |
| --- | --- |
| `id` | The entity's identity in this file, a whole number; see [Ids](#ids). |
| `name` | Its name. |
| `parent` | The zero-based position of its parent in this file's `entities`. |
| `mesh` | The `name` of a `mesh` entry. |
| `material` | The `name` of a `material` entry. |
| `prefab` | The `name` of a `prefab` entry: this entity is an [instance](#instances). |
| `visibility` | `"Inherited"`, `"Hidden"` or `"Visible"`. |
| `transform` | Its `Transform`'s fields. |
| `components` | Every other component: name to an object of fields. |
| `removed` | For an instance: [components taken off](#removed-components). |
| `overrides` | For an instance: [changes and additions below its top](#overrides). |

`removed` and `overrides` on an entity with no `prefab` are ignored and dropped by the next save.

### Parents

`parent` is a position in this file's `entities` array, never an id. A position past the end, below zero, or a chain that loops back (an entity its own ancestor) is refused. A parent may come after its child in the file. An entity with no `parent` is a root. Inserting or removing an entry moves every position after it.

### Mesh and material

An entity is drawn when it names a mesh and a material. A mesh with no material draws nothing, and a key with no entry in `assets` draws nothing and is not noted.

### Transform

`transform` holds Bevy's `Transform`, its fields flattened under dotted names:

| Field | Left out |
| --- | --- |
| `translation.x`, `translation.y`, `translation.z` | 0 |
| `rotation.x`, `rotation.y`, `rotation.z`, `rotation.w`: a unit quaternion | 0, 0, 0, 1 |
| `scale.x`, `scale.y`, `scale.z` | 1 |

`"transform": {}` is a Transform at the origin. Positions are relative to the parent. A turn of angle θ about one axis is that axis's field at sin(θ/2) and `rotation.w` at cos(θ/2): 90 degrees about Y is `"rotation.y": 0.70710677, "rotation.w": 0.70710677`. An entity with no `transform` has no Transform unless a component it carries requires one, as a mesh, a camera and a light do. `Transform` listed among `components` is refused.

### Visibility

`visibility` is a string. `Visibility` listed among `components` is refused.

## Components

`components` is an object from a component's name to an object of its fields. `{}` puts the component on with every field as it starts: a marker, or a component at its defaults.

### Names

| Whose | Name in the file | Examples |
| --- | --- | --- |
| Bevy's, and the engine's own (Rust or C#) | The short type name; the full Rust path where two types share one | `Camera3d`, `DirectionalLight`, `Projection`, `Sprite`, `UiDocument`, `AudioListener` |
| A game's or a package's Rust | The short type name, as Bevy's | `Orbit` |
| A game's or a package's C# | `[AbyssComponent(Name = "...")]` where given; else its full name: namespace, enclosing types, its own, joined by dots | `Abyss.Orbit.Wobble`, `Abyss.Physics3D.BoxCollider3D`, `Acme.Demo.Spin` |

A name nothing has is looked up as a name a component had before: `[FormerlySerializedAs("Old")]` on a C# struct, `#[reflect(@FormerlySerializedAs("Old"))]` on a Rust type, and a C# struct's bare type name, so an older file's `Wobble` finds `Abyss.Orbit.Wobble` where no other component claims it. A name still found nowhere is kept on the entity as a missing component, with a note, where its values are numbers or strings; one holding an object value is not restored, with a note. Either way the load goes on, so a misspelled name shows only as a note.

### Fields

Fields are named as the code names them: a C# field as declared (`Every`, `Speed`), Bevy's in snake_case (`shadow_maps_enabled`). A nested struct's fields are flattened with dots: `translation.x`, `Size.X`, `Offset.Y`. A field renamed with `[FormerlySerializedAs("Old")]` is found by its old name. A field left out keeps the value the component starts with: its initializer in C#, its `Default` in Rust.

A component that is an enum itself keeps its value under the empty name:

```json
"Msaa": { "": "Off" },
"Projection": { "": { "Orthographic": { "scaling_mode": { "FixedVertical": { "viewport_height": 23.556484 } } } } }
```

### Values

| Field | Written as | Example |
| --- | --- | --- |
| A number | A JSON number | `"Height": 0.25` |
| A whole number | Digits, every bit kept | `"layer": 3` |
| A `bool` | `1` or `0`; `true` and `false` read the same | `"shadow_maps_enabled": 1` |
| Infinity, NaN | The strings `"Infinity"`, `"-Infinity"`, `"NaN"` | |
| A field of several numbers | An array, on one line | `"size": [14.115552, 1.4375145]` |
| An optional number (`Option` in Rust) | The number or array alone; `null` for none | |
| A C# enum | Its value's name; a `[Flags]` enum's names together; a value with no name, its number. A number, or a name in `[FormerlySerializedAs]`, reads too | `"Kind": "Kinematic"`, `"Style": "Bold, Italic"` |
| A Bevy enum | Its variant's name, or `{ "Variant": { fields } }` | `"Hidden"`, `{ "LinearRgba": { "red": 1.0, "green": 0.55797195, "blue": 0.55797195, "alpha": 1.0 } }` |
| A text (`FixedText32` to `FixedText256`, `SharedText`) | A string | |
| A reference | An object, below | |

A Bevy enum's variant may leave fields out: they keep what the variant held, or start as picking it starts them, as `{ "Perspective": { "fov": 0.5 } }`. A variant or a field the enum does not have is noted. Copy an enum's shape from a file the editor wrote. A list of objects or of lists, such as a Line's points `[[0.0, 0.0, 0.0], [1.0, 0.0, 0.0]]` or a Spline's knots `[{ "position": [0.0, 0.0, 0.0], "mode": "Auto", "handle_in": [0.0, 0.0, 0.0], "handle_out": [0.0, 0.0, 0.0] }]`, is handed to the component whole.

### References

| Field | Written as |
| --- | --- |
| `PrefabRef` | `{ "prefab": "prefabs/enemy.prefab", "guid": "…" }` |
| A sound clip | `{ "audio": "audio/step.wav", "guid": "…" }` |
| An animator controller | `{ "controller": "animators/fox.controller", "guid": "…" }` |
| A UI document | `{ "ui": "ui/inventory.ui", "guid": "…" }` |
| `AssetRef<T>` | `{ "asset": "…", "guid": "…" }` |
| `FileRef` | `{ "file": "scenes/Main/Plane.abynav", "guid": "…" }` |
| `EntityRef` | `{ "entity": 4128 }`, or `{ "entity": null }` for none |
| `LocalizedString` | `{ "string": "Menu.Play", "table": "<the table's guid>", "entry": 3 }`, or `{ "string": null }` |

For a file, the path may be `null` where only the identity is known, and the `guid` may be left out to find the file by its path. For a localized string, a load goes by `table` and `entry`; `string` is the entry's name for whoever reads the file.

An `EntityRef` holds the `id` of the entity it names. The id is looked for in the field's own prefab instance first, then in each instance around that, then in the whole scene, so a field inside a prefab names its own instance's part by the prefab's id for it. An id nothing has names none, with a note.

Some of Bevy's and the engine's components hold a file in a shape the engine reads itself, as a sprite's image:

```json
"image": { "guid": "c422fb0101874d5c972be8027ce5a717", "image": "textures/TestRect.png" }
```

### Lists

A list component (`[AbyssList]`) holds `Count`, how many items it has, and each item's fields under its place in the list, `[i].Field`:

```json
"Path": { "Count": 2, "[1].Wait": 1.5 }
```

## What a file leaves out

| Left out | Why |
| --- | --- |
| `GlobalTransform` | Worked out from the transforms; a load brings it back with the Transform. |
| `InScene`, `PrefabInstance`, `PrefabPart`, `SceneEntityId`, `UiTemplate` | A load puts them on; the file says them as `id` and `prefab`. |
| `ChildOf`, `Name`, `Mesh3d`, `MeshMaterial3d` | Written as `parent`, `name`, `mesh` and `material`. |
| What Bevy works out: `InheritedVisibility`, `ViewVisibility`, `Aabb` | Written by hand, a load drops it with a note. |
| What Bevy works out inside a component: a camera's matrices, its aspect ratio | Recomputed. |
| A field at the value a load gives it | Unless the component has `[SerializeAllFields]` (C#), `#[reflect(SerializeAllFields)]` (Rust), or the project sets `<AbyssForceSerializeAllFields>true</AbyssForceSerializeAllFields>`. |
| A component another one requires, holding just what the requirement gives it | A load brings it back with the one that requires it. |

## Prefabs and instances

### A prefab

A `.prefab` is the same document. It has exactly one root, the entity with no `parent`; one with more or none builds nothing where it is placed. The root's `id` is the prefab's id for its top. A prefab made in the editor has its top at the origin.

A model's prefab is made by its import, in `cache/models/<first two hex digits of the model's guid>/<guid>.prefab` beside `assets/`. Read it for the model's entity ids and mesh labels; never edit it.

### Instances

An entity with `prefab` stands, in the world, for the prefab's whole tree, in the place of the prefab's root:

- its `id` is this file's own, not the prefab root's;
- `name`, `mesh` and `material` replace the root's where given;
- `transform`, `visibility` and `components` are merged over the root's, field by field, and a component the root lacks is added;
- `removed` takes the root's components off, before the merge;
- `overrides` change and add below the top.

```json
{
  "id": 988100602401,
  "name": "pyramid",
  "material": "acme.demo://materials/stripes.mat",
  "prefab": "pyramid"
}
```

A prefab that cannot be found, read or built leaves its instance as a bare entity holding only what the scene says of its top, with a note. It is no longer an instance, so saving that scene in the editor writes the bare entity and the link to the prefab is lost.

### Overrides

Each entry of `overrides` has an `id`. Its keys, in the order the editor writes them: `id`, `parent`, `name`, `mesh`, `material`, `prefab`, `visibility`, `transform`, `components`, `removed`, `overrides`.

- **A change** has no `parent`. `id` is the prefab's id for one of its entities. `name`, `mesh` and `material` replace that entity's, `transform`, `visibility` and `components` are merged field by field, and `removed` takes components off. An id the prefab no longer has is dropped with a note.
- **An addition** has `parent`: the **id**, not a position, of the entity it hangs from, which is one of the prefab's ids (the prefab root's for directly under the top) or another addition's. `id` is a new one this file gives it. A parent no longer there puts it at the instance's top, with a note.
- **An added instance** is an addition with `prefab`, the `name` of a `prefab` entry in this file. Its `name`, `mesh`, `material`, `transform`, `visibility`, `components` and `removed` change its own top, and its own `overrides` go inside it. `prefab` without `parent` is refused.

`mesh` and `material` in an override are keys of this file's `assets`, not the prefab's; a key this file lacks keeps the prefab's, with a note.

Two additions, the second under the first, in an instance of the pyramid model, whose prefab's root is `98673828937998` and whose drawn part `Pyramid` is `132261978795462` (Orbit sample, `orbit.scene`):

```json
{
  "id": 268088393610566,
  "name": "pyramid (4)",
  "prefab": "pyramid",
  "transform": { "translation.x": -2.26, "translation.y": -3.04 },
  "overrides": [
    { "id": 158383252119487, "parent": 132261978795462, "name": "pyramid (1)", "transform": { "translation.x": -1.1800001, "translation.y": 3.04 } },
    { "id": 80157806814683, "parent": 158383252119487, "name": "Pyramid", "mesh": "models/pyramid.gltf#Meshes/Pyramid", "material": "material2", "transform": {} }
  ]
}
```

An instance added directly under the top of another instance of the same model:

```json
"overrides": [ { "id": 94078432017986, "parent": 98673828937998, "name": "pyramid (3)", "prefab": "pyramid" } ]
```

### Removed components

`removed` lists components by the names the file uses; a mesh and a material are taken off as `Mesh3d` and `MeshMaterial3d`. On the instance's entity it takes off the root's, in a change that entity's, in an added instance its top's. A component both removed and listed in `components` is the file's own. From the engine's tests:

```json
{ "id": 77, "prefab": "bell", "removed": [ "Follower" ], "overrides": [ { "id": 82, "removed": [ "Mesh3d", "MeshMaterial3d" ] } ] }
```

### Variants

A variant is a prefab whose root is an instance of another prefab, its base. Its root has its own `id`, a `prefab` naming the base, and `overrides` that name the base's entities by the base's ids. Additions hang from base ids, the base root's for directly under the top. The variant may also hold entities of its own with `parent` positions under its root. From the engine's tests, `chest.prefab` (root `11` Chest, `12` Lid, `13` Lock) and its variant `red.prefab`:

```json
{
  "abyssScene": 1,
  "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "…" } ],
  "entities": [
    {
      "id": 21, "name": "Red Chest", "prefab": "chest",
      "overrides": [
        { "id": 12, "transform": { "translation.y": 1.5 } },
        { "id": 22, "parent": 11, "name": "Gem", "transform": { "translation.y": 2 } }
      ]
    }
  ]
}
```

An instance of `red.prefab` names the base's entities by the base's ids (`13` for the Lock), the variant's additions by their ids (`22`), and the variant's top by the variant root's id (`"parent": 21` hangs an addition under it). A variant can be the base of another.

### Nesting

A prefab can hold instances of other prefabs: entities with `prefab` and a `parent` position. In a file that places the outer prefab:

- the nested instance's top is named by its id in the outer prefab;
- a part inside the nested instance is named by an id mixed from the nested instance's id and the part's: a 48-bit hash the editor computes, which matches no entity in any file. Leave such ids as they are, and make new overrides of this kind in the editor. A part named by its own id is not found, and the change is dropped with a note.

Instances nest up to 16 deep. A prefab holding itself, directly or round a ring, builds the inner instance empty, with a note.

## Ids

- Whole numbers. The editor gives each entity a random one from 1 to 2^48 − 1 (281474976710655), which every JSON reader holds exactly.
- Unique among a file's entities and the additions inside its instances. Two entities with one id load with a note, and whatever names that id finds only one of them.
- Overrides in every file that places a prefab, and `EntityRef` fields, name entities by these ids: changing a prefab entity's id drops the changes that name it.
- An entity with no `id` loads, cannot be overridden or named by a field, and gets one when the editor saves.

## Sidecars

Beside every file under `assets/` is `<file>.abyss`, holding the file's identity, as `Main.scene.abyss` in the 3D template:

```json
{
  "version": 1,
  "guid": "27aaf76d486f5c87de4b402ed2e00732"
}
```

A sidecar can also hold import settings under `import`, and an address and labels.

- A file with no sidecar is given one, with a new identity, when the editor scans the project: as it opens, and when it notices files come or go. A game run without the editor gives it none and finds the file by its path.
- Two files with one identity, as a copied sidecar makes, are noted `'<path>' has the same id as '<path>', so it was given a new one`. The scan keeps the identity for whichever file it reaches first, so references by identity may then follow the copy.
- A file moved outside the editor keeps its identity only if its sidecar moves with it.

## What the reader refuses

A refused file does not open. The editor logs `'<file>' could not be opened: <reason>` as an Error; a playing game logs `<path> could not be loaded: <reason>` under `scene`; a build stops and names the file. The reasons:

| Reason | Cause |
| --- | --- |
| `This is not JSON.` | A syntax error. |
| `A scene is a JSON object.` | The top is not an object. |
| `This has no 'abyssScene' number in it, so it is not a scene file.` | Missing or not a number. |
| `This scene is version N and this build reads version 1 alone. ...` | Any version but 1. |
| `an entity lists Transform among its components, where it is written as its own 'transform'.` | `Transform` or `Visibility` under `components`. |
| `Entity A names entity P as its parent, and this scene has N entities.` | `parent` out of range. |
| `Entity A is its own ancestor through entity P. ...` | A parent chain that loops. |
| `The asset 'X' is a 'K', which is not image, material, mesh or prefab.` | Unknown `kind`. |
| `an asset has no 'name'.`, `the asset 'X' has no 'kind'.` | A required key missing. |
| `The image 'X' has no path, so nothing can load it.` | An image without `path`. |
| `The prefab 'X' has neither a path nor an identity, so nothing can find it.` | A prefab entry without `path` and `guid`. |
| `The color of 'X' has N channels rather than four.` | `color` or `emissive` not four numbers. |
| `The material 'X' is drawn 'M', which is not an alpha mode this build knows.` | Unknown `alphaMode`. |
| `The material 'X' lays V by the second UV set, which is not one of color, ...` | Unknown word in `uv1Textures`. |
| `An override has no 'id', ...` | An override without `id`. |
| `Entity N of an instance names the prefab 'X' and nothing it hangs from, ...` | `prefab` in an override without `parent`. |
| `The id of an entity is not a whole number, ...` | A fractional or negative id. |
| `The field 'F' names an entity by V, which is not an id.` | A bad `{ "entity": ... }`. |
| `The field 'F' names a string by V, which is no table and entry.` | A bad `{ "string": ... }`. |
| `The field 'F' names a prefab by V, which is not a path.` | A reference whose path is not a string or `null`. |
| `'V' is not a number, and a value has to be one.` | A string inside an array of numbers. |
| `<what> should be <kind> and is <kind>.` | A key of the wrong JSON type: `components` not an object, `visibility` not a string, `removed` not an array of strings. |

## Notes a load writes

A note does not stop the load; it says what was left out or changed. The editor shows each as a Warning in the Logs panel, the status line saying `— N notes in Logs, the first: …` after `opened <file>: N entities`. A playing game logs `<path>: <note>` under `scene`. The ones a hand edit causes:

| Note | Cause |
| --- | --- |
| `nothing in this world declares 'X', so what the scene holds of it is kept on its entities, ...` | A component name nothing has, often a misspelled one, or the game's scripts not built. |
| `nothing in this world is called 'X', and what the scene holds of it is not all numbers, so it was not restored ...` | The same, holding an object value. |
| `'C' has no field called 'F' in this world, so that value was dropped` | A misspelled field. |
| `'C.F' holds N values here and M in the scene` | An array of the wrong length. |
| `'C.F' could not be set to what the scene says: ...` | An enum value or variant the field does not have. |
| `'C' is worked out rather than kept by a scene, so the scene's copy of it was not restored` | A computed component written by hand. |
| `'C' has no default the engine can make one from, so it was not restored` | A component that cannot be made from nothing. |
| `'C.F' names entity N, which the scene has none of, so it names none` | An `EntityRef` to an id nothing has. |
| `no mesh called 'X' has been given to this world and the scene names no file for it, ...` | A mesh entry with no path that is no shape and was not named in code. |
| `'<path>' could not be loaded: ...` | An image, mesh or material file missing or unreadable. |
| `'X' is not a prefab in this scene, so nothing was built for it` | `prefab` naming a key that is missing or not a prefab. |
| `'<prefab>' could not be built: ...` | The prefab is not in the project, not imported yet, or cannot be read. |
| `'<prefab>' has N roots and a prefab has exactly one, so nothing was built for it` | A prefab with several roots. |
| `this scene changed entity N of an instance and the prefab no longer has it, so the change was dropped` | A change naming an id the prefab lacks. |
| `an entity this scene added inside an instance hangs from N, which the prefab no longer has, ...` | An addition's `parent` naming an id that is not there. |
| `a change inside an instance draws with 'X', which the scene does not have, so the prefab's is kept` | An override's `mesh` or `material` key missing from `assets`. |
| `'A' and 'B' are both entity N, so what names it finds only one of them: write another id for one of them in the file` | A repeated id. |
| `the material 'M' is textured with 'X', which this scene does not have, so that slot was left empty` | A texture key with no `image` entry. |
