# Coming from Unity

The Abyss editor is laid out like Unity's, and many shortcuts match. In code, a game is entities, components that hold only data, and systems that run over them.

## The editor

| Unity | Abyss |
| --- | --- |
| Hierarchy, Inspector, Project, Scene and Game views | The same panels, in the same places |
| Console | **Logs** |
| W, E, R, T, F, Ctrl+D, Ctrl+P | The same keys |
| GameObject menu | **Entity** menu |
| Project Settings, Preferences | **Edit ▸ Project Settings**, **Edit ▸ Preferences** |
| Build Settings | **File ▸ Build Settings** (Ctrl+Shift+B) |
| Package Manager, Asset Store | **Window ▸ Package Manager**, and the Store on abyssengine.net |

See [The editor's windows](../manual/getting-started/editor.md).

## Entities, components and systems

| Unity | Abyss |
| --- | --- |
| GameObject | **Entity**, an id that components attach to |
| Component | **Component**, a struct of data with no methods |
| `MonoBehaviour.Update` | **System**, a function that runs each frame over the entities with its components |
| `FixedUpdate` | A system marked `[AbyssSystem(Fixed = true)]` |
| `Start`, `Awake` | A plugin's `Build`, its `Started` hook, or a flow |
| Coroutine | **Flow**, an `async` method that awaits frames, seconds or loads |
| Singleton manager | **Resource**, a struct the world holds once, or a **service** |
| `GetComponent<T>()` | `T` in the system's parameters |
| Tag | A component that a system's query asks for |
| Layers | **Layers**, in **Project Settings** |
| Transform, on every GameObject | Optional |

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
| `[Range]`, `[Tooltip]`, `[HideInInspector]`, `[FormerlySerializedAs]` | The same |
| `[ColorUsage]` | The same, on a `Vector3` or `Vector4` |
| `[ExecuteAlways]` | The same, on a plugin whose systems also run while editing |
| `[SerializeField]` | Not needed |
| A prefab, GameObject or ScriptableObject field | `PrefabRef`, `EntityRef`, `AssetRef<T>` |
| An `AudioClip` field | `AudioClipRef` |
| A scene's name in a string | `SceneRef` |
| Any other asset field | `FileRef` |

## Prefabs and scenes

Prefabs work as in Unity, with instances, overrides, variants and nesting. See [Scenes and prefabs](../manual/concepts/scenes-and-prefabs.md).

| Unity | Abyss |
| --- | --- |
| `Instantiate(prefab, position, rotation)` | `context.Commands.Instantiate(prefab, position, rotation)` |
| `Destroy(gameObject)` | `context.Commands.Despawn(entity)` |
| `SceneManager.LoadSceneAsync` | `context.Scenes.Load(key, SceneMode.Additive)` |
| Imported model | A prefab, with import settings in the Inspector |

## Assets and loading

| Unity | Abyss |
| --- | --- |
| `.meta` files and GUIDs | `.abyss` files beside each asset, with its ID |
| Addressables | **Addressable** assets, with addresses and labels |
| `Addressables.LoadAssetAsync<T>("key")` | `context.Assets.LoadPrefab(Addresses.Enemy)`, with a generated key |
| `Resources.Load` | An address, or a slot on a component |
| ScriptableObject | **Data asset**, a struct marked `[DataAsset]` |
| Custom project settings | A struct marked `[ProjectSettings]` |
| PlayerPrefs | **Preferences**, classes marked `[Preferences]` |

An address that changes fails the build at the line that uses it. See [Assets, identities and addresses](../manual/concepts/assets.md).

## Features

| Unity | Abyss |
| --- | --- |
| Input System | [Input actions](../manual/input/actions.md), on the **Input** page of **Project Settings** |
| Rigidbody and colliders | Rigidbody 3D and colliders, in the [Physics 3D](../manual/physics-3d/bodies.md) package |
| Rigidbody2D and 2D colliders | Rigidbody 2D and colliders, in the [Physics 2D](../manual/physics-2d/bodies.md) package |
| CharacterController | Character Controller 3D, Character Controller 2D |
| NavMesh, NavMeshAgent | Nav Mesh Surface 3D, Nav Mesh Agent 3D, in the [Navigation](../manual/navigation/navmeshes.md) package |
| Animator, Animator Controller, Animation window | [Animator](../manual/animation/animator.md), the **Animator** panel, the **Animation** window |
| Particle System, Trail Renderer, Line Renderer | [Particle Emitter](../manual/effects/particle-emitter.md), Trail, Line |
| Sprite Renderer, Sprite Editor, Sorting Layers | [Sprite](../manual/2d/sprites.md), Sprite Editor, Sorting Layer and Order in Layer |
| Tilemap, Tile Palette | [Tilemap](../manual/2d/tilemaps.md), **Tile Palette** panel |
| 2D lights, Pixel Perfect Camera, Cinemachine for 2D | [2D lights](../manual/2d/lights-2d.md), Pixel Perfect Camera, [Camera Follow 2D](../manual/2d/cameras-2d.md) |
| UI Toolkit, UXML, USS | [UI documents](../manual/ui/documents.md) and style sheets |
| AudioSource, AudioMixer | [Audio Source](../manual/audio/sources.md), buses in the **Audio** panel |
| Profiler | **Window ▸ Profiler** |
| `Debug.Log` | `Log.Info`, `Log.Warning`, `Log.Error` |
| Gizmos, editor scripts, menus, windows | An `[EditorOnly]` plugin, with `context.Gizmos`, handles, menu items and windows |
| WebGL build | Web build, in **Build Settings** ([Build and run your game](../manual/getting-started/build.md)) |

## Differences

| Topic | Unity | Abyss |
| --- | --- | --- |
| Axes | Left-handed, +Z forward | Right-handed, +Y up, forward is -Z, in meters. Imported models are converted. |
| Rotation | `Quaternion`, edited as Euler angles | `Transform` stores a quaternion as `RotationX` to `RotationW`. Use `System.Numerics.Quaternion` with it. |
| Update order | Rarely under your control | Systems run in the order plugins add them, or as `schedule.RunBefore` orders them. Instead of `LateUpdate`, add the system later. |
| Destroyed objects | Check for null | Queries stop finding a removed entity. |
| Spawning and destroying | Happens right away | Applied after the frame's systems run ([Changing the world](../manual/concepts/ecs.md#changing-the-world)). |
| Entering Play | Domain reload, if on | Every Play reloads your C#, so static fields reset. Stop restores the scene. |
| Rust | Not available | A game can add [Rust](../manual/concepts/rust.md) beside its C#. The engine is Bevy. |

## See also

- [A first 3D game](first-3d-game.md)
- [Entities, components and systems](../manual/concepts/ecs.md)
- [C# in a game](../manual/concepts/csharp.md)
