# Coming from Unity

The Abyss editor is laid out like Unity's, and many shortcuts match. In code, an Abyss game is entities, components that hold only data, and systems that run over them. This page maps Unity terms to Abyss.

## The editor

| Unity | Abyss |
| --- | --- |
| Hierarchy, Inspector, Project, Scene and Game views | **Hierarchy**, **Inspector**, **Project**, **Scene** and **Game** panels, in the same places |
| Console | **Logs** |
| W, E, R, T, F, Ctrl+D, Ctrl+P | The same keys |
| GameObject menu | **Entity** menu |
| Project Settings, Preferences | **Edit ▸ Project Settings**, **Edit ▸ Preferences** |
| Build Settings | **File ▸ Build Settings** (Ctrl+Shift+B) |
| Package Manager, Asset Store | **Window ▸ Package Manager**, and the Store on abyssengine.net |
| Unity Hub | The Abyss Hub |

See [The editor's windows](../manual/getting-started/editor.md).

## Entities, components and systems

| Unity | Abyss |
| --- | --- |
| GameObject | **Entity**, an id that components attach to |
| Component | **Component**, a struct of data with no methods |
| `MonoBehaviour.Update` | **System**, a function that runs every frame over every entity with the components it asks for |
| `FixedUpdate` | A system marked `[AbyssSystem(Fixed = true)]` |
| `Start`, `Awake` | A plugin's `Build`, its `Started` hook, or a flow |
| Coroutine | **Flow**, an `async` method that awaits frames, seconds or loads |
| Singleton manager | **Resource**, a struct the world holds once, or a **service** for an object |
| `GetComponent<T>()` | `T` in the system's parameters |
| Tag | A component that a system's query asks for |
| Layers | **Layers**, on the **Layers** page of **Project Settings** |
| Transform, on every GameObject | Optional. An entity that's only data has no Transform. |

A component holds the data:

```csharp
[AbyssComponent]
public partial struct Mover
{
    public float Speed = 2f;   // meters a second
}
```

A system acts on every entity that has it, once a frame:

```csharp
public static partial class Moving
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Move(ref Transform transform, in Mover mover, in SystemContext context)
    {
        transform.TranslationX += mover.Speed * context.DeltaTime;
    }
}
```

See [Entities, components and systems](../manual/concepts/ecs.md) and [C# in a game](../manual/concepts/csharp.md).

## Component fields

A component is an `unmanaged` struct. It holds numbers, vectors, enums, fixed-size text and lists, and references as ids. It can't hold a `string`, a `List<T>` or an object reference. Every field is saved, public or private.

| Unity | Abyss |
| --- | --- |
| `[Range]`, `[Tooltip]`, `[HideInInspector]` | The same, on a field |
| `[FormerlySerializedAs]` | The same, on a renamed field or a renamed component |
| `[ExecuteAlways]` | The same, on a plugin whose systems also run while editing |
| `[ColorUsage]` | The same, on a `Vector3` or `Vector4` shown as a color |
| `[SerializeField]` | Not needed |
| A prefab field | `PrefabRef` |
| A GameObject field | `EntityRef` |
| A ScriptableObject field | `AssetRef<T>` |
| Any other asset field | `FileRef` |

## Prefabs and scenes

Prefabs work as in Unity, with instances, overrides, variants and nesting. See [Scenes and prefabs](../manual/concepts/scenes-and-prefabs.md).

| Unity | Abyss |
| --- | --- |
| `Instantiate(prefab, position, rotation)` | `context.Commands.Instantiate(prefab, position, rotation)` |
| `Destroy(gameObject)` | `context.Commands.Despawn(entity)` |
| `SceneManager.LoadSceneAsync` | `context.Scenes.Load(key, SceneMode.Additive)` |
| Scenes in Build | **File ▸ Build Settings** |
| Imported model | A prefab, with import settings in the Inspector |

## Assets and loading

| Unity | Abyss |
| --- | --- |
| `.meta` files and GUIDs | `.abyss` files beside each asset, with its ID |
| Addressables | **Addressable** assets, with addresses and labels |
| `Addressables.LoadAssetAsync<T>("key")` | `context.Assets.LoadPrefab(Addresses.Enemy)`, with a typed key the build generates |
| `Resources.Load` | An address, or a slot on a component |
| ScriptableObject | **Data asset**, a struct marked `[DataAsset]` |
| Custom project settings | A struct marked `[ProjectSettings]` |
| PlayerPrefs | **Preferences**, classes marked `[Preferences]`, read through `world.Preferences` |

An address that changes, or an asset that's no longer addressable, fails the build at the line that uses it. See [Assets, identities and addresses](../manual/concepts/assets.md).

## Features

| Unity | Abyss |
| --- | --- |
| Input System | Input actions in `settings/input.json`, on the **Input** page of **Project Settings** ([Input actions](../manual/input/actions.md)) |
| Rigidbody and colliders | Rigidbody 3D and colliders, in the Physics 3D package ([Bodies and colliders](../manual/physics-3d/bodies.md)) |
| Rigidbody2D and 2D colliders | Rigidbody 2D and colliders, in the Physics 2D package ([Bodies and colliders](../manual/physics-2d/bodies.md)) |
| CharacterController | Character Controller 3D, Character Controller 2D |
| NavMesh, NavMeshAgent | Nav Mesh Surface 3D, Nav Mesh Agent 3D, in the Navigation package ([Navmeshes](../manual/navigation/navmeshes.md)) |
| Animator, Animator Controller, Animation window | **Animator**, the **Animator** panel, the **Animation** window ([The Animator](../manual/animation/animator.md)) |
| Particle System, Trail Renderer, Line Renderer | Particle Emitter, Trail, Line ([Particle Emitter](../manual/effects/particle-emitter.md)) |
| Sprite Renderer, Sprite Editor, Sorting Layers | Sprite, Sprite Editor, Sorting Layer and Order in Layer ([Sprites](../manual/2d/sprites.md)) |
| Tilemap, Tile Palette | Tilemap, **Tile Palette** panel ([Tilemaps](../manual/2d/tilemaps.md)) |
| 2D lights, Pixel Perfect Camera, Cinemachine for 2D | [2D lights](../manual/2d/lights-2d.md), Pixel Perfect Camera, Camera Follow 2D ([2D cameras](../manual/2d/cameras-2d.md)) |
| UI Toolkit, UXML, USS | UI documents and style sheets ([UI documents and controls](../manual/ui/documents.md)) |
| AudioSource, AudioMixer | Audio Source, buses in the **Audio** panel ([Sounds and audio sources](../manual/audio/sources.md)) |
| Profiler | **Window ▸ Profiler** |
| `Debug.Log` | `Log.Info`, `Log.Warning`, `Log.Error`, shown in **Logs** |
| Gizmos, `OnDrawGizmos` | `context.Gizmos`, in an `[EditorOnly]` plugin |
| Editor scripts, menus, windows | An `[EditorOnly]` plugin, for Scene view handles, menu items and windows |
| WebGL build | Web build, in **Build Settings** ([Build and run your game](../manual/getting-started/build.md)) |

## Differences

| Topic | Unity | Abyss |
| --- | --- | --- |
| Axes | Left-handed, +Z forward | Right-handed, +Y up, +Z toward the viewer, so forward is -Z. Imported models are converted. Units are meters. |
| Rotation | `Quaternion`, edited as Euler angles | `Transform` stores a quaternion as `RotationX` to `RotationW`. Use `System.Numerics.Quaternion` to work with it. The Inspector shows degrees. |
| Update order | Rarely under your control | Systems run in the order plugins add them. `schedule.RunBefore` orders two systems. Instead of `LateUpdate`, add the system later. |
| Destroyed objects | Check for null | Entities are ids. Queries stop finding a removed entity. |
| Spawning and destroying | Happens right away | Systems record commands, applied after the frame's systems run ([Changing the world](../manual/concepts/ecs.md#changing-the-world)). |
| Entering Play | Domain reload, if on | Every Play reloads your C#, so static fields reset. Stop restores the scene. |
| Rust | Not available | A game can add Rust beside its C#. The engine is Bevy ([Rust in a game](../manual/concepts/rust.md)). |

## See also

- [A first 3D game](first-3d-game.md)
- [Entities, components and systems](../manual/concepts/ecs.md)
- [C# in a game](../manual/concepts/csharp.md)
