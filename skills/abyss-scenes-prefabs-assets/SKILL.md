---
name: abyss-scenes-prefabs-assets
description: Work with scenes, prefabs and assets in an AbyssEngine game. Covers the assets/ folder; the .abyss sidecar beside every asset (GUID identity, import settings, address, labels, group), which must stay with its file; the editor's cache/ folder; making scenes and prefabs, prefab overrides and variants; loading, unloading and instancing scenes and prefabs from C# (context.Scenes, context.Assets, LoadPrefab, Instantiate, SceneMode, PrefabRef); addressables, labels, groups and packs (game.abypack, settings/addressables.json, settings/build.json); and models, textures and materials as assets (.gltf, .glb, .fbx, .obj, .png, .mat). Use it when moving, renaming, copying, deleting or adding asset files, when loading an asset or scene from code, when writing Addresses.* or Labels.* keys, when fixing build error ABYSS026 (an asset loaded by a string), or when changing a model's or texture's import settings.
license: MIT OR Apache-2.0
---

# Scenes, prefabs and assets

Everything a game ships that is not code lives under `assets/`. The editor tracks each file by the identity in its sidecar, imports it into `cache/`, and the build writes a typed key for each addressable asset, which code loads it by. Most asset bugs come from breaking one of those three.

## The project's folders

| Folder | What it holds | In version control |
| --- | --- | --- |
| `assets/` | Models, images, sounds, `.mat`, `.scene`, `.prefab`, `.anim`, `.ui`, `.css`, `.asset`, each with its `.abyss` sidecar | Yes, sidecars included |
| `shaders/` | The game's shaders, each with its sidecar | Yes |
| `settings/` | Project settings as JSON, `build.json` and `addressables.json` among them | Yes |
| `cache/` | The editor's imports (textures, `.abymesh` meshes, sounds, per-platform imports) and its per-computer state | Never |
| `builds/` | What the editor builds | Never |

- `cache/` and `builds/` each hold a `.gitignore` of `*` that the editor writes. Don't commit them, edit files inside them, or delete those `.gitignore` files. Deleting `cache/` is safe, but the editor then imports everything again.
- `cache/` is output, never a source. Change the source file or its import settings and let the editor import it again.
- `dotnet run` draws models from the editor's imports in `cache/`, so a model the editor has never imported is not drawn. After adding a model, open the project in the editor once.

## Sidecars: `<file>.abyss`

Beside every asset file, and beside a folder once it is ticked Addressable, there is a JSON sidecar with the same name plus `.abyss`, such as `grunt.prefab.abyss`. It holds:

- `guid`: the file's identity, 32 hex digits, made once. Scenes, prefabs, `.mat` files, `PrefabRef` fields and the generated keys find the file by its identity first.
- `import`: the import settings that differ from the defaults.
- For a model, `clips`, `meshes`, `materials` and `blendShapes`, which its import writes. The keys of its parts are made from these.
- For a video, `tracks`, which the editor reads from its header. The keys of its sound tracks are made from these.
- `address`, `labels` and `group` once the file is Addressable.

Rules:

- Commit every sidecar with its file. Never delete, regenerate or "clean up" sidecars, never change `guid` or `version`, and never add `*.abyss` to a `.gitignore`.
- Move or rename the file and its sidecar together: `git mv art/rock.png props/rock.png` and then `git mv art/rock.png.abyss props/rock.png.abyss`. A file that turns up without its sidecar counts as a new asset, with a new identity, default import settings and no address. Everything that named it by identity loses it, and its key disappears.
- Delete a file and its sidecar together.
- Duplicate an asset with the editor's Ctrl+D. If you copy a file together with its sidecar, two files share one `guid`. The editor then gives one of them a new identity and drops its address, and that may be the original. If you have to copy by hand, copy the file alone.
- Don't write a sidecar for a new file. The editor writes one when it opens the project or notices the file. Until then the file has no identity and no key.
- Change import settings, Addressable, labels and group in the editor's Inspector, or, with the editor's MCP server `abyss` connected, with its `set_asset` tool: `inspect_asset` gives a file's settings by name, with what each can be set to, and its address row. The editor writes sidecars from what it holds in memory and may not notice a sidecar edited on disk while it runs. If you have to edit one by hand (to add `"address"`, say), close the editor first and change only `address`, `labels` and `group`.

## Scenes and prefabs

- A scene is a `.scene` file. A prefab is a `.prefab` in the same JSON format, with one entity at its top. To read or edit either by hand, use the **abyss-editing-scenes** skill. This one does not cover the format.
- Make them in the editor. **File ▸ New Scene...** (Ctrl+N) or **Scene** in the Project panel's **+** menu makes a scene. Dragging an entity from the Hierarchy onto a Project folder makes a prefab of it. **New Prefab Variant** in a prefab's or a model's right-click menu makes a variant, which follows its base wherever it changed nothing.
- An instance follows its prefab. What a scene changes in an instance (a field, an added or removed component, an added entity) is an override. Apply an override to the prefab, or revert it, in the Inspector.
- Each model (`.gltf`, `.glb`, `.fbx`, `.obj`) is a read-only prefab that its import makes. Change it through its import settings or make a variant of it. A model's instances have no Apply.
- The scenes a build includes are the ones ticked in **File ▸ Build Settings...**, saved in `settings/build.json`. The first ticked scene opens when the game starts. A built game reads each scene as a binary `.abyscene` image from its pack, never as JSON.

## Load by key, never by a string

Loading by a string anywhere in a game's or a package's code is build error **ABYSS026**. That covers the `World` overloads that take a path (`LoadPrefab`, `LoadPrefabs`, `LoadImage`, `LoadMesh`, `LoadMaterial`, `LoadClip`, `LoadAudioClip`, `LoadShader`), `world.SceneLoader.Load(string)`, and any key or `LabelName` built from a string. It applies whether the string is a literal or computed. `context.Assets`, `context.Scenes`, `flow.Assets` and `flow.Scenes` have no string loads at all.

```csharp
world.LoadPrefab("enemies/grunt.prefab");             // ABYSS026
new SceneAddress("scenes/arena.scene");               // ABYSS026: a key made from a string
context.Assets.LoadPrefab(Addresses.Enemies.Grunt);   // right
```

The source generator writes the keys from the sidecars as the game compiles. No editor is needed for that.

- Only an **Addressable** asset has a key. That includes scenes: being ticked in Build Settings doesn't give a scene a key. If there is no key, tick Addressable on the file or on a folder above it. Don't fall back to a path.
- `Addresses` has a nested class for each folder of an address and a key for each file, named without its extension: `scenes/arena.scene` is `Addresses.Scenes.Arena`, and an address of `pyramid` is `Addresses.Pyramid`. Words are capitalized (`main menu` becomes `MainMenu`, `frames_angle_0` becomes `FramesAngle0`), a name that would start with a digit gets a leading `_`, and a name that is already taken gets its kind added: `CoinImage`, or `FoxModel` for `models/fox/fox.glb`.
- `Labels.<Name>` is a `LabelName` for each label. `Shaders.<Name>` is a `ShaderAddress` for every shader that has a sidecar, addressable or not.
- A shader's key holds a key for each value of its binding-0 struct and each texture, named as words (`glow_color` becomes `GlowColor`) and typed by what each holds: `context.Assets.Set(material, Shaders.Glow.Speed, 2f)`, `context.Assets.SetTexture(material, Shaders.Water.Ripples, image)`. Set a custom shader's values this way, never by a string name such as `SetFloat(material, "speed", ...)`, which is warning **ABYSS072** where a project shader takes that value. Only a vector of integers has no key. The Standard material's values have keys under `Shaders.Standard` (`Color`, `Emissive`, `Metallic`, `Roughness`, `Reflectance`, `AlphaCutoff`, `Tiling`, `Offset`).
- Keys are typed: `PrefabAddress` (prefabs and models), `SceneAddress`, `ClipAddress`, `MeshAddress`, `MaterialAddress`, `ImageAddress`, `AudioAddress`, `ShaderAddress` and `FontAddress` (a `.ttf`, an `.otf`, or a file a package's importer made a font of, such as a bitmap font's `.fnt`, once the editor has imported it; `element.SetFont(Addresses.Fonts.Titans)`). A sliced image's slices are `SliceAddress` keys under `Slices` (`world.SetSpriteImage(entity, Addresses.Sprites.Hero.Slices.Run0)`); an imported file's images are under `Images` (`Addresses.Sprites.Hero.Images.Sheet`). A data asset's key is typed by its kind, `DataAddress<Weapon>`: a `.asset` file's (`context.Assets.Data(Addresses.Items.Sword)`) or one an importer made, under `Data` (`Addresses.Items.Weapons.Data.Axe`); an imported file's sounds are `AudioAddress` keys under `Sounds` (`Addresses.Sfx.Ui.Sounds.Jump`), its meshes and materials `MeshAddress` and `MaterialAddress` keys under `Meshes` and `Materials` as a model's are (`Addresses.Props.Tree.Meshes.Model`), its clips `ClipAddress` keys on its own as a model's are (`Addresses.Sprites.Hero.Walk`), and its prefabs `PrefabAddress` keys under `Prefabs` (`Addresses.Levels.One.Prefabs.Arena`). `.ui`, `.css` and `.controller` files have no key. A component's slot names them instead; an `AssetRef<T>` field names a data asset by its identity.
- A model's key holds its parts: `Addresses.Models.Door.Open` (a clip), `.Meshes.Frame`, `.Materials.Wood` and `.BlendShapes.<Name>`. They come from the names the import writes into the sidecar, so they exist only after the editor has imported the model. Naming a blend shape by a string when a model in the project has that shape is error **ABYSS043**. Use its key.
- A game's keys are `internal` and live in its root namespace. A package's keys are `public` and live in the package's namespace, such as `Acme.Demo.Addresses.Materials.Stone`.
- Don't guess a key's name. Work it out from the sidecar's `address`, or copy it from the asset's Inspector. For a literal string, the ABYSS026 message names the key it most likely meant, or says why there is none.
- When an asset is unticked, given a new address or deleted, its key goes away and the build fails where the key is used. Fix the code that uses it. The keys are written again from the sidecars each time the game compiles.
- To keep an asset in save data, store `Addresses.Swords.Long.Id` (an `AssetGuid`) and make the key again with `PrefabAddress.FromId(id)`. Every key type has a `FromId`. Never save paths.
- For a prefab that a designer picks in the Inspector, give a component a `PrefabRef` field and load it with `context.Assets.LoadPrefab(component.Field)`. It doesn't need to be Addressable, and the build packs it anyway.

## Load, instance and unload from code

This example assumes `scenes/arena.scene` and `enemies/grunt.prefab` are ticked Addressable:

```csharp
using System.Numerics;
using Abyss.Core;
using MyGame;

[assembly: AbyssPlugin<ArenaPlugin>]

namespace MyGame;   // the game's root namespace

public sealed class ArenaPlugin : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.AddFlow("Arena", static async flow =>
        {
            SceneId arena = flow.Scenes.Load(Addresses.Scenes.Arena, SceneMode.Additive);
            if (await flow.Loaded(arena) != SceneState.Active)
            {
                return;   // the load failed; the log says why under "scene"
            }

            PrefabId grunt = flow.Assets.LoadPrefab(Addresses.Enemies.Grunt);
            if (await flow.Loaded(grunt) == AssetState.Loaded)
            {
                // Put in the arena scene, so unloading the scene takes the instance too.
                flow.World.Instantiate(grunt, new Vector3(0f, 0f, -5f), Quaternion.Identity, scene: arena);
            }

            flow.Assets.Release(grunt);   // the instance keeps holding what it uses

            await flow.Seconds(30f);
            flow.Scenes.Unload(arena);
            await flow.Unloaded(arena);
        });
}
```

- In a system, use `context.Assets`, `context.Scenes` and `context.Commands.Instantiate(prefab, position, rotation, parent: ..., scene: ...)`, and declare `structural: StructuralAccess.None.AndInstantiate`. Add `.AndSetScene` for `Commands.Spawn(archetype, count, scene)` or `MoveToScene`. A missing declaration throws. In a flow, use `flow.Assets`, `flow.Scenes` and `flow.World.Instantiate`. For systems and plugins, see the **abyss-components-and-systems** skill.
- A load returns its id at once, and the asset arrives in the background. Check `context.Assets.StateOf(id) == AssetState.Loaded` or `context.Scenes.StateOf(scene)`, or `await flow.Loaded(id)`. `Instantiate` on a prefab that is still loading builds the instance once the load finishes.
- Loads are counted. Load once, keep the `PrefabId` (or its `.Value`) in a resource or a component, and `Release` it once. Calling `LoadPrefab` every frame takes another hold every frame.
- Despawning an instance's top entity despawns the whole instance.
- `SceneMode.Single`, the default, unloads every other scene once the new one is shown. `SceneMode.Additive` keeps the others. Anything code spawns or instances belongs to no scene unless it is given `scene:`, so no scene unload removes it.
- `hold: true` keeps a loaded scene `Ready` until `Scenes.Activate(scene)` is called. `pace: ScenePace.Gradual` brings a large scene in a few entities per frame, and `Unload(scene, ScenePace.Gradual)` takes it out the same way. `world.SceneLoader.Budget` (4 ms by default) is how much time each frame spends building scenes.

## Addressables, labels and packs

- Tick **Addressable** on a file or a folder in the Inspector. The address starts as the file's path, can't contain `#`, and **Simplify** turns it into the file name. Every file inside a ticked folder is addressable by the folder's address plus its path inside it. Each address belongs to one file and can't be another file's path: the Inspector refuses such an address, and a build stops on one that came about another way (a folder ticked, a sidecar edited) and names the files.
- `context.Assets.LoadPrefabs(Labels.Wave1)` loads every addressable prefab and model that carries the label.
- Each **group** is a pack. **Default** goes into `game.abypack` with the build's scenes, and every other group gets its own pack (`Level 2` becomes `level2.abypack`). An **Add-on** group is built into a folder beside the game instead of shipping with it, and is attached later through `flow.Packs`. The groups are listed in `settings/addressables.json`, and each asset's group is stored in its sidecar.
- A built game reads only its packs, with no folders and no sidecars. The packs hold the scenes ticked in Build Settings and everything they reach, every prefab a `PrefabRef` names, and the addressable assets. An asset that only code reaches and that is not Addressable is left out of the build.
- **Window ▸ Addressables** lists every addressable asset by group, and its **Build Packs** button writes the packs without building the executable. For builds, see the **abyss-building-games** skill.

## Models, textures and materials

- Import settings live in the sidecar's `import` block, which holds only what differs from the defaults. Change them in the Inspector and click **Apply**, or with `set_asset`. The editor imports the file again in the background, and every instance follows. A built game can't import anything.
- **Models** are imported in meters with +Y up. A model's meshes go into one `.abymesh` file in `cache/`, and its nodes become its prefab. It is drawn with its own materials until a `.mat` file is put in a slot of its **Materials** tab. **Extract Materials** writes them out as `.mat` files in a `Materials` folder beside the model.
- **Textures** get mipmaps, a Max Size of 2048, bilinear filtering, repeat wrapping and Normal Quality compression by default. Set **Texture Type** to **Normal Map** on every normal map, including an image a model names: that image is imported by its own settings, not by how the model uses it. Use **Single Channel**, or turn sRGB off, for masks and other data. Use **Sprite (2D and UI)** for 2D and interface images. Use Compression **None** where code reads exact pixels with `PixelsOf`.
- A **material** `.mat` file is JSON with its `shader` (`standard` or a file in `shaders/`), `values`, `textures` and their `ids`. Edits in the Inspector are saved to the file as they are made, not with the scene. Everything drawn with a `.mat` shares it, so use `context.Assets.CopyMaterial` to give one entity its own. Changing a loaded material from code with `UpdateMaterial` or `Set` doesn't write the file.
- A **data asset** `.asset` file is JSON with its kind's full name as `type` and its `fields` by name. The Inspector writes each edit to the file at once.
- With the editor's MCP server `abyss` connected, `inspect_asset` reads a material's shader, values and textures, or a data asset's fields, with what each takes, and `set_asset` changes them as one step of the editor's undo. It refuses a value the shader or the kind doesn't take, so prefer it to editing the file by hand.
- Load an asset's pieces by key: `LoadMaterial(Addresses.Materials.Red)`, `LoadImage(Addresses.Icons.Coin)`, `LoadMesh(Addresses.Models.Door.Meshes.Frame)`. Give them to entities with `context.Commands.SetMesh` and `SetMaterial`, declaring `AndSetMesh` and `AndSetMaterial`.

## Manual

- [Assets, identities and addresses](https://abyssengine.net/docs/manual/concepts/assets): the assets folder, sidecars, moving and copying, importing, addresses, labels, groups, keys in code, reference fields (`PrefabRef`, `EntityRef`, `AssetRef<T>`, `FileRef`), packs and add-ons.
- [Scenes and prefabs](https://abyssengine.net/docs/manual/concepts/scenes-and-prefabs): what a scene saves, making and saving scenes, loading, holding and unloading them from code, prefabs, overrides, variants, nesting and unpacking, models as prefabs, and instancing from code.
- [Models](https://abyssengine.net/docs/manual/graphics/models): formats, every model import setting, cameras, clips for another model, and a model's parts and their keys.
- [Textures](https://abyssengine.net/docs/manual/graphics/textures): every texture import setting, compression on each platform, and images made and read from code.
- [Meshes and materials](https://abyssengine.net/docs/manual/graphics/meshes-and-materials): the Mesh 3D and Mesh Material 3D sections, `.mat` files and their Inspector, and materials and meshes made from code.
- [Build and run your game](https://abyssengine.net/docs/manual/getting-started/build): Build Settings, what a build writes into which pack, and how a built game starts.
- [C# in a game](https://abyssengine.net/docs/manual/concepts/csharp): the systems, plugins and flows that loading code runs in, and typed keys.
- [The Project panel](https://abyssengine.net/docs/manual/editor/project-panel): moving, renaming, copying and deleting files in the editor, each with its sidecar.
