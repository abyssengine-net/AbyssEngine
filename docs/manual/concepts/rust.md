# Rust in a game

Most games are written all in C#. A game can also have a Rust crate of its own, in its `rust` folder, whose plugins are ordinary Bevy plugins linked into the same library as the engine.

## When to use Rust

C# systems read Bevy's memory directly, and in the engine's benchmark over half a million entities, a C# system runs as fast as the same system in Rust. Use Rust when you need one of these:

- A crate from Bevy's ecosystem, such as a plugin someone else wrote.
- A component that holds what C# can't, such as an asset `Handle`, a `String` or an enum with data.
- A hot loop that gains from auto-vectorization. Rust's compiler turns simple loops into SIMD instructions on its own, and .NET's doesn't.

## The rust folder and its crate

To make the crate, open the Project panel's **+** menu and choose **Rust Crate**. It writes `rust/Cargo.toml` and `rust/src/lib.rs`, named after your game. A game in `Space.Rocks` gets the crate `space-rocks` and the plugin `SpaceRocksPlugin`. The Project panel shows the `rust` folder once it has a file in it.

```toml
[package]
name = "space-rocks"
version = "0.1.0"
edition.workspace = true
publish = false

[dependencies]
abyss-ffi = { workspace = true }
bevy_app = { workspace = true }
bevy_ecs = { workspace = true }
```

The crate names the engine and Bevy with `workspace = true`. Add other Bevy crates the same way, such as `bevy_reflect`, `bevy_transform`, `bevy_time` or `bevy_gizmos`. The build writes the workspace, a `Cargo.toml` and a `Cargo.lock` at the game's root, with the engine's versions. They hold paths on your computer, so the templates' `.gitignore` leaves them out.

The build compiles the engine, your crate and the Rust of any packages into one native library. The editor and `dotnet run` load it, and a built game links it into its executable.

You need Rust installed. A build that can't find `cargo` stops and says where to get it. The first build compiles Bevy and takes a while. Later builds compile only what changed.

A package can have Rust too, in `packages/<id>/rust`, compiled on the machine that builds the game. Your crate can depend on a package's crate by its name, with `workspace = true`.

## Plugins

The crate's `lib.rs` starts with one plugin:

```rust
use bevy_app::{App, Plugin, Update};

/// Installed into every world the engine makes, after its window, assets and renderer.
pub struct SpaceRocksPlugin;

impl Plugin for SpaceRocksPlugin {
    fn build(&self, app: &mut App) {
        app.add_systems(Update, update);
    }
}

abyss_ffi::plugin!(SpaceRocksPlugin);

/// Runs on each of Bevy's frames while the game plays.
fn update() {}
```

`abyss_ffi::plugin!` names a plugin for the engine to install, and that's all the registering it needs. The engine installs your plugins after its window, assets and renderer. Adding a Bevy plugin that the engine already added is refused, the log says so, and your plugin's installation stops there. Check whether it's there first, as crates in Bevy's ecosystem usually do.

Plugins from separate `plugin!` calls are installed in no set order. When order matters, name a tuple, such as `plugin!((Physics, AfterPhysics))`.

Your Rust systems run only while the game plays, and the startup schedules run again at every Play. A plugin named `plugin!(#[execute_always] Placing)` also runs while you edit, for things that follow the Inspector as you type.

## Components and resources

A Rust component is a Bevy component that derives `Reflect`. The Inspector shows it and scenes save it. With `#[reflect(Component, Default)]`, **Add Component** offers it too:

```rust
use abyss_ffi::{Range, Tooltip};
use bevy_ecs::prelude::*;
use bevy_reflect::prelude::*;
use bevy_transform::components::Transform;

/// Moves an entity round a circle in the ground plane.
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default)]
#[require(Transform)]
pub struct Orbit {
    #[reflect(@Tooltip("How far from the center, in meters."))]
    pub radius: f32,
    #[reflect(@Range(0.0, 10.0))]
    #[reflect(@Tooltip("How fast it goes round, in radians a second."))]
    pub speed: f32,
    pub angle: f32,
}

impl Default for Orbit {
    fn default() -> Self {
        Self { radius: 1.0, speed: 1.0, angle: 0.0 }
    }
}
```

`#[require(Transform)]` is a Bevy required component, so adding an `Orbit` to an entity without a `Transform` brings one.

Field attributes have the same names as the C# attributes, written as Bevy's custom reflection attributes:

| Attribute | Description |
| --- | --- |
| `@Range`, `@Tooltip`, `@HideInInspector` | Work as in C#. |
| `@FormerlySerializedAs` | Works as in C#. A Rust field can carry only one. |
| `@ColorUsage(false, true)` | Shows a `Color` field with no alpha and with HDR. |
| `@EntitySlot` | Shows a `u64` that holds an entity's bits as an entity slot. |
| `@VariantDefault(2.5)` | Sets the starting value of a number inside an enum variant, for when that variant is picked. |

`#[reflect(Component, Default, SerializeAllFields)]`, with `abyss_ffi::ReflectSerializeAllFields` in scope, makes scenes save every field, as `[SerializeAllFields]` does in C#.

A resource is a Bevy resource that derives `Reflect`, added with `init_resource` or `insert_resource`. When you press Stop in the editor, resources from your game's crate go back to their values at Play.

## Systems

A Rust system is an ordinary Bevy system that your plugin adds in `build`. `Res<Time>` starts at zero at Play and stands still while the game is paused.

Your `Update` systems run right after the engine's, which include your C# frame systems. So a Rust system in `Update` sees what C# wrote that frame, and one in `PostUpdate` sees the world positions Bevy worked out from it. `FixedUpdate` systems step on the same fixed clock as C# systems marked `Fixed`.

A system can draw for whoever edits the game with Bevy's `Gizmos`. It reads the editor's selection from the `EditorSelection` resource, which is empty in a built game:

```rust
fn draw(mut gizmos: Gizmos, selection: Res<EditorSelection>, orbits: Query<(Entity, &Orbit, &GlobalTransform)>) {
    for (entity, orbit, at) in &orbits {
        let color = if selection.is_selected(entity) { PICKED } else { RESTING };
        gizmos.circle(Isometry3d::new(at.translation(), Quat::from_rotation_x(FRAC_PI_2)), orbit.radius, color);
    }
}
```

These lines show in the Scene panel only. From an `#[execute_always]` plugin, they also show while you edit.

A panic in one of your systems is reported in the **Logs** panel with where it happened, and the rest of the frame runs.

## How C# sees a Rust component

A Rust component needs nothing declared in C#. The Inspector, **Add Component** and scene files find it by its name, `Orbit`, or by its full Rust path where two types share a name.

A C# system finds it by name too. Rust can reorder a struct's fields, so C# asks the engine where each field is:

```csharp
ComponentLayout orbit = schedule.World.LayoutOf("Orbit");
ComponentField radius = orbit["radius"];

schedule.Add("Shrink orbits", [orbit.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<float> radii = chunk.GetFieldView<float>(0, radius);
        for (int row = 0; row < radii.Length; row++)
        {
            radii[row] *= 0.99f;
        }
    }
});
```

The layout lists the fields that are plain numbers or booleans. A nested struct's fields get dotted names, such as `translation.x` in a `Transform`. Fields it can't describe, such as a `Handle`, a `String` or an enum, are left out. Reading a field this way is slower than reading a component declared in C#. A Rust query with `Changed<Orbit>` sees writes from C#.

It doesn't work the other way. A component declared in C# has no Rust type, so a Rust system can't name it in a `Query`. When both languages need the same data, declare it in Rust.

## Limits

- **Rust loads once per editor session.** When a build changes your game's or a package's Rust, the editor asks whether to **Restart** or restart **Later**. Restart asks about unsaved scene changes and reopens the game. C# changes need no restart.
- **Statics keep their values between Plays.** Every Play reloads your C# but not your Rust, so a `static`, a `OnceLock` or a `thread_local!` keeps what the last Play left in it. Keep state in resources, which Stop puts back, or reset it in your plugin's `build`.
- **Ordering against the engine's systems has no effect.** Your schedules are separate from the engine's, so `.after(TransformSystems::Propagate)` orders your system against nothing. Your `PostUpdate` already runs after all of the engine's.
- **Schedules you run yourself also run while you edit.** That includes a schedule your plugin runs itself and one you insert into Bevy's main schedule order.
- **Some panics still end the game's loop**, such as one in a schedule your plugin runs itself, or in the render world.

## In the Scripting API

- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [FieldView\<T\>](../../api/abyss.core.fieldview-1.md): a Rust component read from C#, a field at a time.

## See also

- [C# in a game](csharp.md)
- [Entities, components and systems](ecs.md)
- [Components from Rust and Bevy](../scripting/rust-components.md)
