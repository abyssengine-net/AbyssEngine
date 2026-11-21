# Coming from Godot

In Godot, a game is a tree of nodes with scripts. In Abyss, it's entities that carry components of data, and systems that run over them. This page maps Godot terms to Abyss.

## The editor

| Godot | Abyss |
| --- | --- |
| Scene dock | **Hierarchy** |
| FileSystem dock | **Project** |
| 2D and 3D viewports | **Scene** panel, with its **2D** switch |
| Run the game in its own window | **Play** (Ctrl+P), in the **Game** panel |
| Output | **Logs** |
| Project Settings, Editor Settings | **Edit ▸ Project Settings**, **Edit ▸ Preferences** |
| Export | **File ▸ Build Settings** (Ctrl+Shift+B) |
| AssetLib | **Window ▸ Package Manager**, and the Store on abyssengine.net |

See [The editor's windows](../manual/getting-started/editor.md).

## Entities, components and systems

| Godot | Abyss |
| --- | --- |
| Node | **Entity**, an id that components attach to |
| Node type (Sprite2D, Camera3D, CharacterBody2D) | **Components** on an entity (Sprite, Camera, Character Controller 2D). An entity can carry many. |
| Script attached to a node | A **component** for the data and a **system** for the behavior |
| `@export` variables | Component fields, shown in the Inspector |
| `_process(delta)` | **System**, a function that runs every frame over every entity with the components it asks for |
| `_physics_process(delta)` | A system marked `[AbyssSystem(Fixed = true)]` |
| `_ready()` | A plugin's `Build`, its `Started` hook, or a flow |
| `await` on a timer or signal | **Flow**, an `async` method that awaits frames, seconds or loads |
| Autoloads | **Resources**, structs the world holds once, and **services** for objects |
| Groups | A component that a system's query asks for |
| Node tree | Entity parents and children, shown in the **Hierarchy**. A child moves with its parent. |

A component holds the data:

```csharp
[AbyssComponent]
public partial struct Mover
{
    public float Speed = 2f;   // meters a second
}
```

A system acts on every entity that has it, once a frame, like `_process`:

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

Code is C# on .NET 10. See [Entities, components and systems](../manual/concepts/ecs.md) and [C# in a game](../manual/concepts/csharp.md).

## Component fields

A component is an `unmanaged` struct. It holds numbers, vectors, enums, fixed-size text and lists, and references as ids. It can't hold a `string`, an array or an object.

| Godot | Abyss |
| --- | --- |
| `@export_range(0, 10)` | `[Range(0f, 10f)]` on the field |
| Tooltip from a doc comment | `[Tooltip("...")]` on the field |
| `@export var target: Node3D` | An `EntityRef` field |
| `@export var enemy: PackedScene` | A `PrefabRef` field |
| `@export var stats: Resource` | An `AssetRef<T>` field, for a data asset |

## Scenes and prefabs

| Godot | Abyss |
| --- | --- |
| Scene you play, such as a level or menu | **Scene**, a `.scene` file |
| Scene you instance, such as a player or coin | **Prefab** |
| Inherited scene | **Variant** |
| Editable children, changed instance values | **Overrides**, with **Revert** and **Apply** in the Inspector |
| `preload("res://enemy.tscn").instantiate()` | `context.Commands.Instantiate(prefab, position, rotation)` |
| `queue_free()` | `context.Commands.Despawn(entity)` |
| `get_tree().change_scene_to_file(...)` | `context.Scenes.Load(key)`, which loads in slices without freezing |

Drag an entity into the **Project** panel to make a prefab. See [Scenes and prefabs](../manual/concepts/scenes-and-prefabs.md).

## Assets and loading

| Godot | Abyss |
| --- | --- |
| `res://` paths | Files in the `assets` folder. Each has a `.abyss` file with its ID, so you can move files freely. |
| `.import` files | The same `.abyss` files, which also hold import settings |
| Custom `.tres` resources | **Data assets**, structs marked `[DataAsset]` |
| Custom project settings | A struct marked `[ProjectSettings]` |
| `ConfigFile` in `user://` | **Preferences**, classes marked `[Preferences]`, read through `world.Preferences` |
| `load("res://...")` | `context.Assets.LoadPrefab(Addresses.Enemy)`, with a typed key the build generates |

Tick **Addressable** in an asset's Inspector to give it an address and labels. A path that changes fails the build at the line that uses it. See [Assets, identities and addresses](../manual/concepts/assets.md).

## Features

| Godot | Abyss |
| --- | --- |
| InputMap, actions | Input actions in `settings/input.json`, on the **Input** page of **Project Settings** ([Input actions](../manual/input/actions.md)) |
| Sprite2D, AnimatedSprite2D | Sprite, and clips from a sprite sheet ([Sprites](../manual/2d/sprites.md)) |
| TileMapLayer, TileSet | Tilemap, **Tile Palette** panel ([Tilemaps](../manual/2d/tilemaps.md)) |
| Camera2D smoothing and limits, ParallaxBackground | Camera Follow 2D, Parallax 2D ([2D cameras](../manual/2d/cameras-2d.md)) |
| PointLight2D, LightOccluder2D | 2D lights ([2D lights](../manual/2d/lights-2d.md)) |
| CharacterBody2D, RigidBody2D, Area2D, CollisionShape2D | Character Controller 2D, Rigidbody 2D, trigger colliders and colliders, in the Physics 2D package ([Bodies and colliders](../manual/physics-2d/bodies.md)) |
| The same in 3D | The Physics 3D package ([Bodies and colliders](../manual/physics-3d/bodies.md)) |
| NavigationRegion3D, NavigationAgent3D | Nav Mesh Surface 3D, Nav Mesh Agent 3D, in the Navigation package ([Navmeshes](../manual/navigation/navmeshes.md)) |
| AnimationPlayer, AnimationTree | Clips in the **Animation** window, the Animator and its controller ([The Animator](../manual/animation/animator.md)) |
| GPUParticles, CPUParticles | Particle Emitter ([Particle Emitter](../manual/effects/particle-emitter.md)) |
| Control nodes, Themes | UI documents and style sheets ([UI documents and controls](../manual/ui/documents.md)) |
| AudioStreamPlayer, audio buses | Audio Source, buses in the **Audio** panel ([Sounds and audio sources](../manual/audio/sources.md)) |
| `print()` | `Log.Info`, `Log.Warning`, `Log.Error`, shown in **Logs** |
| `@tool` scripts | A plugin marked `[ExecuteAlways]` |
| Editor plugins | An `[EditorOnly]` plugin, for Scene view handles, menu items and windows |
| Web export | Web build, in **Build Settings** ([Build and run your game](../manual/getting-started/build.md)) |

## Differences

| Topic | Godot | Abyss |
| --- | --- | --- |
| Signals | Nodes connect signals | Systems read data, such as a field another system set, physics contacts, UI clicks or animation events (`context.Events<T>()`). |
| Axes | +Y down in 2D | +Y up in 2D as in 3D. 3D axes match Godot's. |
| Units | Pixels in 2D | Meters in 3D. In 2D, a sprite's size in units is its pixels divided by its image's **Pixels Per Unit**. |
| Rotation | `rotation`, in radians | `Transform` stores a quaternion as `RotationX` to `RotationW`. Use `System.Numerics.Quaternion` to work with it. The Inspector shows degrees. |
| Order | Tree order | Systems run in the order plugins add them. `schedule.RunBefore` orders two systems. |
| Adding and removing | `add_child` and `queue_free` from any script | Systems record commands, applied after the frame's systems run ([Changing the world](../manual/concepts/ecs.md#changing-the-world)). |
| Play | The game runs in its own window | The game runs in the **Game** panel. Every Play reloads your C#, and Stop restores the scene. |
| Rust | GDExtension, for native code | A game can add Rust beside its C#. The engine is Bevy ([Rust in a game](../manual/concepts/rust.md)). |

## See also

- [A first 2D game](first-2d-game.md)
- [Entities, components and systems](../manual/concepts/ecs.md)
- [C# in a game](../manual/concepts/csharp.md)
