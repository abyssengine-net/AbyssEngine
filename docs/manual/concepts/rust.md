# Rust in a game

Most games are written all in C#. A game can also have a Rust crate of its own, in its `rust` folder, whose plugins are ordinary Bevy plugins linked into the same library as the engine.

## When to use Rust

In the engine's benchmark, a C# system runs as fast as the same system in Rust. Use Rust when you need one of these:

- A crate from Bevy's ecosystem, such as a plugin someone else wrote.
- A component that holds what C# can't, such as an asset `Handle`, a `String` or an enum with data.
- A hot loop that gains from auto-vectorization, which Rust's compiler does and .NET's doesn't.

## The rust folder and its crate

1. Install Rust.
2. In the Project panel's **+** menu, choose **Rust Crate**.

This writes `rust/Cargo.toml` and `rust/src/lib.rs`, named after your game. A game in `Space.Rocks` gets the crate `space-rocks` and the plugin `SpaceRocksPlugin`. The crate names the engine and Bevy with `workspace = true`:

```toml
[dependencies]
abyss-ffi = { workspace = true }
bevy_app = { workspace = true }
bevy_ecs = { workspace = true }
```

Add other Bevy crates the same way, such as `bevy_transform` or `bevy_gizmos`. The crate also has `[lints] workspace = true`; a crate without it still builds, and cargo warns that it does not inherit the workspace's lints. The build compiles the engine, your crate and the Rust of any packages into one native library. The first build compiles Bevy and takes a while.

The build writes `rust-toolchain.toml` beside your project, so your Rust is built with the engine's toolchain and not with your computer's default one. To pin another toolchain, write your own `rust-toolchain.toml`. The build leaves a file of your own alone.

## Plugins

The crate's `lib.rs` starts with one plugin:

```rust
use bevy_app::{App, Plugin, Update};

pub struct SpaceRocksPlugin;

impl Plugin for SpaceRocksPlugin {
    fn build(&self, app: &mut App) {
        app.add_systems(Update, update);
    }
}

abyss_ffi::plugin!(SpaceRocksPlugin);

fn update() {}
```

`abyss_ffi::plugin!` names a plugin for the engine to install after its window, assets and renderer. Adding a Bevy plugin that the engine already added is refused, so check whether it's there first. When the order of your plugins matters, name a tuple, such as `plugin!((Physics, AfterPhysics))`.

Your Rust systems run only while the game plays. A plugin named `plugin!(#[execute_always] Placing)` also runs while you edit.

## Components and resources

A Rust component is a Bevy component that derives `Reflect`. The Inspector shows it and scenes save it. With `#[reflect(Component, Default)]`, **Add Component** offers it too:

```rust
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default)]
#[require(Transform)]
pub struct Orbit {
    #[reflect(@Tooltip("How far from the center, in meters."))]
    pub radius: f32,
    #[reflect(@Range(0.0, 10.0))]
    pub speed: f32,
    pub angle: f32,
}

impl Default for Orbit {
    fn default() -> Self {
        Self { radius: 1.0, speed: 1.0, angle: 0.0 }
    }
}
```

| Attribute | Description |
| --- | --- |
| `@Range`, `@Tooltip`, `@HideInInspector` | Work as in C#. |
| `@FormerlySerializedAs` | Works as in C#. A Rust field can carry only one. |
| `@ColorUsage(false, true)` | Shows a `Color` field with no alpha and with HDR. |
| `@EntitySlot` | Shows a `u64` that holds an entity's bits as an entity slot. |
| `@VariantDefault(2.5)` | Sets the starting value of a number inside an enum variant. |

`#[reflect(Component, Default, SerializeAllFields)]`, with `abyss_ffi::ReflectSerializeAllFields` in scope, makes scenes save every field.

A resource is a Bevy resource that derives `Reflect`, added with `init_resource` or `insert_resource`. Stop in the editor puts your crate's resources back to their values at Play.

## Systems

A Rust system is an ordinary Bevy system that your plugin adds in `build`. Your `Update` systems run right after the engine's, so they see what your C# systems wrote that frame. `FixedUpdate` systems step on the same fixed clock as C# systems marked `Fixed`.

A system can draw in the Scene panel with Bevy's `Gizmos`, and read the editor's selection from the `EditorSelection` resource. A panic in one of your systems is reported in the **Logs** panel, and the rest of the frame runs.

In a built game, a panic ends the game. Its message, where it happened and its stack are written to the game's log first, and the next start lists the run as one that never ended (see [Crashes in a built game](../editor/logs-and-crash-reports.md#crashes-in-a-built-game)). A C# system that throws is still logged, and the rest of the frame runs.

## How C# sees a Rust component

The Inspector, **Add Component** and scene files find a Rust component by its name, `Orbit`, with nothing declared in C#. A C# system asks the engine where each field is:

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

The layout lists the fields that are plain numbers or booleans. A nested struct's fields get dotted names, such as `translation.x`. Reading a field this way is slower than reading a component declared in C#. A Rust system can't name a component declared in C#, so when both languages need the same data, declare it in Rust.

## Limits

- **Rust loads once per editor session.** When a build changes your Rust, the editor asks whether to **Restart** now or **Later**.
- **Statics keep their values between Plays.** A `static`, a `OnceLock` or a `thread_local!` keeps what the last Play left in it. Keep state in resources, which Stop puts back, or reset it in your plugin's `build`.
- **Ordering against the engine's systems has no effect.** Your `PostUpdate` already runs after all of the engine's.

## In the Scripting API

- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [FieldView\<T\>](../../api/abyss.core.fieldview-1.md) and [ReadOnlyFieldView\<T\>](../../api/abyss.core.readonlyfieldview-1.md): a Rust component read and written from C#, a field at a time.

## See also

- [C# in a game](csharp.md)
- [Entities, components and systems](ecs.md)
- [Components from Rust and Bevy](../scripting/rust-components.md)
