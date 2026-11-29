//! Components and systems the engine itself owns, in Rust, with layouts C# can read.
//!
//! Elsewhere C# declares components and Rust stores them, which suits gameplay: the script
//! author knows what a `Health` is and the engine does not need to. But engine data such as a
//! transform is needed by rendering, physics and culling in a shape they agree on, and its
//! propagation is engine work, so a small set of components is declared here and C# binds to
//! them by name. That lets a hosted `bevy_ecs` system and a C# system share the same columns.
//!
//! # The transform is Bevy's
//!
//! [`Transform`] and [`GlobalTransform`] are [`bevy_transform`]'s own, since the renderer
//! positions cameras and meshes with them; a separate engine transform would be a second
//! source of truth that nothing draws. Bevy's are `#[repr(Rust)]`, so C# reads them at the
//! field offsets [`crate::reflect`] recovers from a real value instead of assuming a layout.
//!
//! That matters: `bevy_transform::Transform` declares `translation`, `rotation`, `scale`, but
//! `glam::Quat` is a sixteen-byte SIMD register, so rustc moves `rotation` to offset 0 and the
//! struct is 48 bytes aligned to 16, not the 40 aligned to 4 the declaration suggests:
//!
//! | Field | Declared | Actual offset |
//! | :--- | ---: | ---: |
//! | `translation` | first | 16 |
//! | `rotation` | second | 0 |
//! | `scale` | third | 28 |
//!
//! A mirror in declaration order would read the quaternion's `x, y, z` as a position on every
//! entity, silently, which is why nothing here writes an offset down.
//!
//! # `GlobalTransform` is a matrix
//!
//! Bevy stores it as `Affine3A`, three basis vectors and a translation, 64 bytes aligned to 16:
//! cheaper to compose and what the renderer wants. The world position is a field, but a world
//! rotation must be decomposed from the matrix.
//!
//! # The zero value is not the identity
//!
//! Components are plain data and spawn zeroed, and a zero transform has zero scale and a zero
//! quaternion, which is no rotation at all. `Transform::IDENTITY` exists for that, and the
//! managed API exposes the same constant; a zeroed transform renders at the origin with no
//! size, which is at least visibly wrong.

use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::Component;
use bevy_ecs::reflect::ReflectComponent;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::layout::FieldKind;

/// A component whose layout the compiler is free to rearrange, and does.
///
/// It is the conformance test for [`crate::layout`], and must be a real registered component
/// in a real world, since what is proven spans the whole boundary: offsets found in Rust,
/// carried across the FFI, and used by C# to read values it could not have located otherwise.
///
/// Its fields are declared byte, eight-byte float, byte, four-byte float, an order Rust does
/// not keep: Rust sorts by alignment to avoid padding, so a C# mirror in declaration order
/// would read `scale` from an unaligned offset. It also derives `Reflect`, so one type has two
/// independently produced field tables, one from `offset_of!` and one recovered from addresses
/// by [`crate::reflect`], which must agree.
///
/// Nothing has it unless a test asks; it costs one component id per world.
#[derive(Component, Reflect, Debug, Clone, Copy, Default, PartialEq)]
pub struct LayoutProbe {
    /// A byte, declared first and almost certainly not stored first.
    pub flag: u8,
    /// An eight-byte float, which the compiler will hoist to keep aligned.
    pub scale: f64,
    /// A second byte, to make the packing non-trivial.
    pub tag: u8,
    /// A four-byte float.
    pub weight: f32,
}

crate::describe_layout!(LayoutProbe {
    flag: FieldKind::U8 => 1,
    scale: FieldKind::F64 => 1,
    tag: FieldKind::U8 => 1,
    weight: FieldKind::F32 => 1,
});

/// Marks an entity the engine spawned for its own work: a camera that draws an interface, a
/// surface an interface is drawn into.
///
/// An editor lists a world's entities, and the engine's own must not be among the game's:
/// the camera drawing the editor has an `is_active`, and one click on it would blank the
/// editor. So the engine marks what it made, as Bevy marks a resource's entity with
/// `IsResource`, and [`crate::inspect::ENTITY_IS_ENGINE`] reports the mark.
///
/// The camera the renderer spawns has it: an editor's Scene view looks through it, which
/// belongs to the editor, not the scene, while a game's own cameras (a *Main Camera*) belong
/// to its scenes, which is what marks every other camera as the game's (see
/// `crate::render::GameView`). So does the light the renderer spawns, which lights a scene
/// without a light of its own and steps aside for one that has (see
/// `crate::render::EngineLight`). No scene lists them, and a snapshot leaves them alone, so
/// Stop never moves the editor's camera.
#[derive(Component, Debug, Clone, Copy, Default)]
pub struct EngineOwned;

/// A three-float vector, shaped like the ones Bevy's own components are built from.
///
/// Exists only to give [`ReflectProbe`] a nested struct to contain. `glam::Vec3` would have been
/// the honest article, and pulling `glam` in for a test type is not worth a dependency when the
/// property being tested - that a struct inside a struct is walked to real offsets - does not
/// depend on which struct it is.
#[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
pub struct ProbeVector {
    /// First axis.
    pub x: f32,
    /// Second axis.
    pub y: f32,
    /// Third axis.
    pub z: f32,
}

/// A component the engine names nowhere, yet readable, writable and addable.
///
/// [`LayoutProbe`] proves the boundary carries a field table, but it was described by hand
/// here, and a plugin's components never are. This one carries only what a plugin author
/// writes (`#[derive(Component, Reflect)]`, `#[reflect(Component, Default)]`) and is on no
/// engine list: C# finds it by name through Bevy's type registry, [`crate::reflect`] recovers
/// its table, and an entity gets one from its own `Default`, exactly as for any plugin
/// component.
///
/// Its shape covers what real Bevy components contain and the macro path cannot express: a
/// nested struct laid out like a `Vec3`; an array; an enum, which is not a number at a byte
/// offset and so must be absent from the table, not described wrongly; and a `String`, which
/// owns memory. The `String` proves the engine does not treat it as plain data: bytes copied
/// into one, as a spawn fills a row, would be a made-up heap pointer, so a spawn or add
/// carrying values refuses it, and its only way onto an entity is its default.
///
/// Nothing has it unless a test asks.
#[derive(Component, Reflect, Debug, Clone, PartialEq)]
#[reflect(Component, Default)]
pub struct ReflectProbe {
    /// A one-byte boolean, first so the nested struct below cannot start at zero.
    pub enabled: bool,
    /// A nested struct, which is how Bevy stores every position and rotation it has.
    pub offset: ProbeVector,
    /// An eight-byte float, which the compiler hoists past everything narrower.
    pub weight: f64,
    /// An array, to prove a `count` survives the recovery.
    pub channels: [u32; 2],
    /// A field the boundary cannot carry. It must not appear in the table at all.
    pub mode: ProbeMode,
    /// Memory the component owns, which no byte pattern can stand in for.
    pub label: String,
}

impl Default for ReflectProbe {
    /// A weight of one and a label, so a probe that arrived through its default is told apart from
    /// one that arrived as zeroes - which is the difference the engine is being tested on.
    fn default() -> Self {
        Self {
            enabled: false,
            offset: ProbeVector::default(),
            weight: 1.0,
            channels: [0; 2],
            mode: ProbeMode::default(),
            label: String::from("probe"),
        }
    }
}

/// A Bevy-registered component holding an entity beside a number, as a game's own Rust component
/// might, for the tests of what an entity field is: described so C# reads it, never written, and
/// left out of a scene, where its number would name nothing. Nothing carries it unless a test asks.
#[derive(Component, Reflect, Debug, Clone, PartialEq)]
#[reflect(Component, Default)]
pub struct AimProbe {
    /// A number, kept by a scene as any is.
    pub weight: f32,
    /// What it aims at.
    pub target: Entity,
}

impl Default for AimProbe {
    fn default() -> Self {
        Self { weight: 1.0, target: Entity::PLACEHOLDER }
    }
}

/// An enum for [`ReflectProbe`] to carry, standing in for every component field that is not a
/// number.
///
/// How Rust encodes a discriminant is Rust's business, so there is no offset and kind that would
/// describe this honestly - which is the point of including it.
#[derive(Reflect, Debug, Clone, Copy, Default, PartialEq, Eq)]
pub enum ProbeMode {
    /// The default variant.
    #[default]
    Off,
    /// The other one.
    On,
}
/// An entity's position, rotation and scale relative to its parent.
///
/// Bevy's own, re-exported: see the module docs for why the engine stopped declaring a twin of it
/// and what that cost. Its layout is not the order it is written in, and nothing in this
/// repository assumes otherwise - the field table C# reads comes from [`crate::reflect`].
pub use bevy_transform::components::Transform;

/// An entity's position, rotation and scale in world space, as an affine matrix.
///
/// Bevy's own, re-exported. Written by [`bevy_transform`]'s propagation; nothing else should write
/// it. Unlike [`Transform`] it is not stored as translation, rotation and scale - see the module
/// docs.
pub use bevy_transform::components::GlobalTransform;

/// Installs Bevy's transform propagation into the app.
///
/// # A plugin, not a system the engine schedules
///
/// Bevy's propagation is three systems that run in order in `PostUpdate`, before the renderer
/// extracts. Reproducing that order in the managed schedule would duplicate upstream's
/// arrangement until an upgrade changes it, so propagation is part of a Bevy frame: a frame
/// that wants it runs one, through `update_bevy` or the windowed runner. Bevy also prunes
/// subtrees nothing below moved: `mark_dirty_trees` pushes a dirty bit up the hierarchy into
/// `TransformTreeChanged`, and propagation skips subtrees without it. A C# system that needs
/// world positions mid-schedule uses [`resolve_transforms`] instead.
///
/// # The task pool comes with it
///
/// `bevy_transform` prunes subtrees only in its `multi_threaded` build. The serial one still
/// runs `mark_dirty_trees`, walking up the hierarchy from every changed entity to write a
/// `TransformTreeChanged` nothing reads (bevy_transform 0.20.1, `src/systems.rs:322` gates the
/// serial module, and `TransformTreeChanged` appears only in the parallel one at
/// `src/systems.rs:485`), which measured nearly twice as slow on 100,000 moving entities. So
/// `multi_threaded` is on, and it needs a `ComputeTaskPool`: `mark_dirty_trees` calls
/// `ComputeTaskPool::get()`, which panics instead of creating one. The pools are global and
/// initialized once per process, so the first world in a headless test run starts threads.
///
/// # Every place has a visibility
///
/// An entity with a `Transform` gets a `Visibility`, `Inherited` unless set. Bevy keeps the
/// two apart, and an empty transform-only entity grouping others would otherwise have none,
/// so what is drawn under it would ignore its hiding, and Bevy warns of it (B0004). Bevy's
/// glTF loader likewise gives every node one (bevy_gltf 0.20.1, `src/loader/mod.rs:1550`),
/// and the engine gives every place one: an empty made in the editor, one a scene or prefab
/// builds, and one a game spawns. It is registered before anything spawns, the only time
/// Bevy accepts a requirement.
pub fn install_transforms(app: &mut bevy_app::App) {
    // The renderer installs this too, and adding a plugin twice panics.
    if !app.is_plugin_added::<bevy_app::TaskPoolPlugin>() {
        app.add_plugins(bevy_app::TaskPoolPlugin::default());
    }

    app.add_plugins(bevy_transform::TransformPlugin);
    app.register_required_components::<bevy_transform::components::Transform, bevy_camera::visibility::Visibility>();
}

/// The name the optional in-schedule transform resolve is registered under.
///
/// Its predecessor was called `PropagateTransforms` and did something different - the renaming is
/// deliberate, so that nobody inherits the change in cost without noticing. See
/// [`resolve_transforms`].
pub const RESOLVE_TRANSFORMS: &str = "ResolveTransforms";

/// Recomputes world transforms immediately, partway through the managed schedule.
///
/// [`install_transforms`] makes every [`GlobalTransform`] correct once a Bevy frame has run,
/// after the managed schedule, which suits the renderer but not a C# system that reads a
/// world position in the frame another system wrote the local one. Adding this between the
/// two gives the reader current values. A game with no Bevy frame, such as a dedicated server
/// driving only the managed schedule, also resolves world transforms this way.
///
/// It is upstream's `propagate_transforms_for`, which walks each matching entity's ancestors
/// and recomputes from scratch, without change detection, so it costs the whole hierarchy
/// each run, where `PostUpdate` skips unchanged subtrees. The `PostUpdate` pass still runs
/// afterward, finds nothing dirty, and does nothing.
pub fn resolve_transforms(
    helper: bevy_transform::helper::TransformHelper,
    query: bevy_ecs::prelude::Query<(bevy_ecs::prelude::Entity, &'static mut GlobalTransform)>,
) {
    bevy_transform::systems::propagate_transforms_for::<()>(helper, query);
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::layout::FieldDescriptor;
    use bevy_math::{Quat, Vec3};

    /// An entity with a transform can be hidden, and so can what is under it: it has a
    /// `Visibility`, `Inherited`, whether it came with nothing else or a game said one of its own.
    #[test]
    fn a_place_in_the_world_has_a_visibility() {
        use bevy_camera::visibility::{InheritedVisibility, Visibility};

        let mut world = crate::AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        let empty = bevy.spawn(Transform::IDENTITY).id();
        let hidden = bevy.spawn((Transform::IDENTITY, Visibility::Hidden)).id();
        let data = bevy.spawn_empty().id();

        assert_eq!(bevy.get::<Visibility>(empty), Some(&Visibility::Inherited));
        assert!(bevy.get::<InheritedVisibility>(empty).is_some());
        assert_eq!(bevy.get::<Visibility>(hidden), Some(&Visibility::Hidden));
        assert_eq!(bevy.get::<Visibility>(data), None, "what is no place has none");
    }

    fn field(fields: &'static [FieldDescriptor], name: &str) -> FieldDescriptor {
        *fields
            .iter()
            .find(|f| f.name.to_bytes() == name.as_bytes())
            .unwrap_or_else(|| panic!("no field named {name} in {fields:?}"))
    }

    #[test]
    fn the_identity_is_not_the_zero_value() {
        // The sharp edge the module docs call out: a component spawns zeroed, and for a transform
        // that is a degenerate value rather than a neutral one.
        let zeroed = Transform {
            translation: Vec3::ZERO,
            rotation: Quat::from_xyzw(0.0, 0.0, 0.0, 0.0),
            scale: Vec3::ZERO,
        };
        assert_ne!(zeroed, Transform::IDENTITY);
        assert_eq!(Transform::default(), Transform::IDENTITY);
    }

    /// The finding that justifies the whole field-table mechanism, pinned as a test.
    ///
    /// If this ever passes trivially - because a Bevy or glam upgrade made the layout match the
    /// declaration after all - the mechanism is still correct and this test has simply stopped
    /// being interesting. If it *fails*, something has started assuming a layout again.
    #[test]
    fn bevys_transform_is_not_stored_in_the_order_it_is_declared() {
        let fields = crate::reflect::fields_of::<Transform>();

        let translation = field(fields, "translation.x").offset;
        let rotation = field(fields, "rotation.x").offset;
        let scale = field(fields, "scale.x").offset;

        assert!(
            rotation < translation,
            "declaration order puts translation first; the compiler puts the quaternion first \
             (translation at {translation}, rotation at {rotation})",
        );
        assert!(translation < scale);

        // A mirror written in declaration order would read the quaternion as a position.
        assert_ne!(translation, 0, "a declaration-order mirror would read translation at 0");
    }

    /// The other half of the same point: the size and alignment are not what the fields suggest.
    ///
    /// Ten floats is 40 bytes aligned to 4. `glam::Quat` is a SIMD register, so the real answer is
    /// 48 aligned to 16 - including eight bytes of tail padding that hold nothing at all.
    #[test]
    fn bevys_transform_is_larger_and_more_aligned_than_its_fields() {
        assert_eq!(size_of::<Transform>(), 48);
        assert_eq!(align_of::<Transform>(), 16);
        assert_eq!(size_of::<GlobalTransform>(), 64);
        assert_eq!(align_of::<GlobalTransform>(), 16);
    }

    /// A recovered table has to be usable, not merely present: every field inside the component,
    /// and no two fields on top of each other.
    ///
    /// This is the property C# relies on when it reads at a reported offset, and it is worth
    /// asserting on a type nobody here wrote - the padding inside `Vec3A` makes `GlobalTransform`
    /// the kind of shape that would catch an off-by-one in the recovery.
    #[test]
    fn a_recovered_table_lies_inside_the_component_and_does_not_overlap() {
        for (fields, size) in [
            (crate::reflect::fields_of::<Transform>(), size_of::<Transform>()),
            (crate::reflect::fields_of::<GlobalTransform>(), size_of::<GlobalTransform>()),
        ] {
            let mut spans: Vec<(u32, u32)> =
                fields.iter().map(|f| (f.offset, f.offset + f.size())).collect();
            spans.sort_unstable();

            for (_, end) in &spans {
                assert!(*end as usize <= size, "a field runs past the end of the component");
            }
            for pair in spans.windows(2) {
                assert!(
                    pair[0].1 <= pair[1].0,
                    "two fields overlap: {:?} and {:?}",
                    pair[0],
                    pair[1]
                );
            }
        }
    }

    /// World space is a matrix, so the thing gameplay usually wants is still a field and the thing
    /// it sometimes wants is not.
    #[test]
    fn a_world_space_position_is_readable_and_a_world_space_rotation_is_not() {
        let fields = crate::reflect::fields_of::<GlobalTransform>();

        assert_eq!(field(fields, "0.translation.x").kind, FieldKind::F32);
        assert!(
            !fields.iter().any(|f| f.name.to_bytes().starts_with(b"0.rotation")),
            "GlobalTransform has no rotation field; recovering one is a decomposition",
        );
    }
}
