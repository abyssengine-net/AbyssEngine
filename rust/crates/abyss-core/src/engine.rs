//! Components and systems the engine itself owns, in Rust, with layouts C# can read.
//!
//! # Why the engine owns any components at all
//!
//! Everywhere else in AbyssEngine, C# declares components and Rust stores them. That is the right
//! default for gameplay: the script author knows what a `Health` is and the engine does not need
//! to.
//!
//! It breaks down the moment the engine has something to say. A transform is not gameplay data -
//! rendering, physics and culling all need it, they need it in a shape they agree on, and the
//! propagation that keeps it correct is engine work. If C# declared `Transform`, every one of
//! those subsystems would be reading a layout it had to take on trust.
//!
//! So a small set of components is declared here and C# binds to them by name rather than
//! registering its own. That is what lets a hosted `bevy_ecs` system and a C# system operate on
//! the same columns.
//!
//! # The transform is Bevy's, and that decision has a history
//!
//! [`Transform`] and [`GlobalTransform`] are re-exports of [`bevy_transform`]'s. They were not
//! always: the engine declared `#[repr(C)]` twins of them, because Bevy's are `#[repr(Rust)]` and
//! a managed mirror of a `#[repr(Rust)]` type is relying on an accident of the current compiler.
//!
//! The twins had to go because the renderer positions cameras and meshes with *Bevy's* types.
//! Gameplay that wrote the engine's transform moved nothing anything could draw, which is not a
//! shortcoming that more code fixes - it is two sources of truth for the same thing.
//!
//! What made the swap possible is [`crate::reflect`]: a component's field offsets can be
//! recovered from a real value rather than assumed, so C# reads Bevy's transform at the offsets
//! Bevy's compiler actually chose. **Describe, do not assume**, applied to the component it was
//! built for.
//!
//! # The accident was real, and it was in the obvious place
//!
//! `bevy_transform::Transform` declares `translation`, then `rotation`, then `scale`, and that is
//! not the order it is stored in. `glam::Quat` is sixteen bytes aligned to sixteen - it is a SIMD
//! register - so rustc hoists `rotation` to offset 0 and the struct is **48 bytes aligned to 16**,
//! not the 40 aligned to 4 that reading the declaration suggests:
//!
//! | Field | Declared | Actual offset |
//! | :--- | ---: | ---: |
//! | `translation` | first | 16 |
//! | `rotation` | second | 0 |
//! | `scale` | third | 28 |
//!
//! A mirror written in declaration order would read the quaternion's `x, y, z` as a position and
//! be wrong about every entity in the world, silently. That is the failure `#[repr(Rust)]` was
//! always capable of, on the single most-read component an engine has, and it is why nothing here
//! writes an offset down.
//!
//! # `GlobalTransform` is not a transform
//!
//! Bevy stores it as an affine matrix - `Affine3A`, three basis vectors and a translation, 64
//! bytes aligned to 16 - rather than as translation, rotation and scale. Composing a hierarchy
//! that way is cheaper and it is the shape the renderer wants, but it means **a world-space
//! rotation is not a field anybody can read**: recovering one is a matrix decomposition. World
//! position is still a field, and is the part gameplay usually wants.
//!
//! # The zero value is not the identity
//!
//! A component in this engine is plain data and spawns zeroed. For most components zero is a
//! sensible starting value; for a transform it is not - zero scale collapses the entity and a zero
//! quaternion is not a rotation at all. `Transform::IDENTITY` exists for that reason and the
//! managed API exposes the same constant. An entity given a zeroed transform renders at the origin
//! with no size, which is wrong in a way that is immediately visible rather than subtle.

use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::Component;
use bevy_ecs::reflect::ReflectComponent;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::layout::FieldKind;

/// A component whose layout the compiler is free to rearrange, and does.
///
/// # Why this ships
///
/// It is the engine's conformance test for [`crate::layout`], and it has to be a real registered
/// component in a real world because the thing being proven spans the whole boundary: offsets
/// discovered in Rust, carried across the FFI, and used by C# to read values it could not have
/// located otherwise.
///
/// The fields are declared in an order Rust will not keep - a byte, then an eight-byte float, then
/// another byte, then a four-byte float. Rust sorts by alignment to avoid padding, so a C# mirror
/// written in declaration order would read `scale` from an unaligned offset and get nonsense. That
/// is precisely the failure that makes `#[repr(Rust)]` components unmirrorable, and the only way
/// to know the field-table path prevents it is to have something shaped like this to try it on.
///
/// It also derives `Reflect`, which is what makes it the pivot of the whole mechanism: the same
/// type then has two independently produced field tables - one from `offset_of!`, one recovered
/// from addresses by [`crate::reflect`] - describing the same bytes. Anything but agreement means
/// one of them is wrong, and that is a test no pair of different types could give.
///
/// Nothing carries it unless a test asks. It costs one component id per world.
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

/// Marks an entity the engine spawned to do its own work: a camera that draws an interface, a
/// surface an interface is drawn into.
///
/// # Why it exists
///
/// An editor lists a world's entities, and until now the ones the engine made for itself were
/// listed beside the game's with nothing to tell them apart. That was untidy while the inspector
/// could only say how big their components were. It stopped being untidy the moment Bevy's
/// components became editable: the camera that draws the editor has an `is_active`, and one click
/// on it would blank the editor that was showing it. The camera that draws an editor's own panels
/// is no part of the game, and is not listed.
///
/// So the engine marks what it made, the way Bevy marks a resource's entity with `IsResource`, and
/// [`crate::inspect::ENTITY_IS_ENGINE`] reports the mark. The camera the renderer spawns carries
/// it too, since the Game view came: an editor's Scene view looks through it, which is the
/// editor's and not the scene's, and a game's own cameras are its scene's - a *Main Camera* -
/// which is what marks every other camera as the game's (see `crate::render::GameView`). So does
/// the light the renderer spawns, since *An entity made in the hierarchy*: it lights a scene that
/// has no light of its own and stands aside for one that has (see `crate::render::EngineLight`),
/// and no scene lists it.
///
/// A snapshot leaves what carries it alone, so Stop never moves the editor's camera.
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

/// A component the engine does not name anywhere, readable, writable and addable anyway.
///
/// # Why this ships too
///
/// [`LayoutProbe`] proves the boundary carries a field table correctly. It cannot prove the thing
/// that actually matters for Bevy's ecosystem, because it was described by hand in this
/// repository, and a plugin's components never will be. This one carries **only** what a plugin
/// author already writes - `#[derive(Component, Reflect)]` and `#[reflect(Component, Default)]` -
/// and is on no list the engine keeps: C# finds it by name through Bevy's type registry, its table
/// is recovered by [`crate::reflect`], and an entity gets one from its own `Default`. It is the
/// stand-in for every component the engine will meet and cannot edit, and it is reached exactly
/// the way one of those is.
///
/// Its shape is chosen to exercise what the macro path cannot express and what real Bevy
/// components actually contain: a nested struct, laid out like a `Vec3`; an array; an enum, which
/// is not a number at a byte offset and so must be *absent* from the table rather than described
/// wrongly; and a `String`, which owns memory. **The `String` is the proof the engine does not
/// treat this as plain data.** Copying bytes into one - which is how a spawn fills a row - would be
/// a heap pointer made up out of nothing, so a spawn or an add that carries values refuses it, and
/// the only way onto an entity is its own default.
///
/// Nothing carries it unless a test asks.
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
/// # Why this is a plugin rather than a system the engine schedules
///
/// Bevy's propagation is three systems that run in order in `PostUpdate`, before the renderer
/// extracts anything. Reproducing that order in the managed schedule would be a second arrangement
/// of the same systems, right until an upgrade changes upstream's. So propagation is **part of what
/// a Bevy frame does**, and a frame that wants it runs one: `update_bevy`, or the windowed runner,
/// which does it every frame.
///
/// # What it does that a hand-written one would not
///
/// Pruning a subtree needs to know that nothing *below* it moved. Bevy 0.19 maintains that:
/// `mark_dirty_trees` pushes a dirty bit up the hierarchy into `TransformTreeChanged`, and
/// propagation skips whole subtrees that lack it.
///
/// # What a schedule can still ask for
///
/// Being after the managed schedule is right for the renderer and wrong for a C# system that
/// wants to read a world position in the frame another system wrote the local one. That case is
/// [`resolve_transforms`], which is a different question and is answered differently.
///
/// # Why the task pool comes with it
///
/// `bevy_transform`'s subtree pruning exists **only** in its `multi_threaded` build. The serial
/// one still runs `mark_dirty_trees`, which walks up the hierarchy from every changed entity
/// writing a `TransformTreeChanged` that nothing then reads (bevy_transform 0.19.1,
/// `src/systems.rs:323` gates the whole serial module, and `TransformTreeChanged` appears only
/// inside the parallel one at `src/systems.rs:486`). Measured here, the serial build cost 1.92 ms
/// on a hierarchy of 100,000 entities that all moved against 1.09 ms for the hand-rolled system it
/// replaced - a regression, paid for a dirty bit nobody read.
///
/// So the `multi_threaded` feature is on, and it needs a `ComputeTaskPool`: `mark_dirty_trees`
/// reaches for one with `ComputeTaskPool::get()`, which **panics** rather than creating one. The
/// pools are global and initialized once per process, so a second world costs nothing, but the
/// first world in a headless test run now starts threads it did not before.
///
/// # A place in the world can be hidden
///
/// **An entity with a `Transform` has a `Visibility`**, `Inherited` unless something says
/// otherwise: Bevy keeps the two apart, and an entity with a transform and nothing drawn - an empty
/// made to group others - had none, so what was drawn under it was seen as what was under nothing,
/// hidden with it never, and Bevy warned of it (B0004). As Bevy's glTF loader gives every node one
/// (bevy_gltf 0.19.1, `src/loader/mod.rs:1539`), so the engine gives every place one: an empty made
/// in the editor, one a scene or a prefab builds - a scene written before this included, which
/// builds as it was - and one a game spawns. Registered before anything is spawned, which is the
/// only time Bevy takes a requirement.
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

/// Recomputes world transforms **now**, part way through the managed schedule.
///
/// # What this is for, and what it is not
///
/// [`install_transforms`] guarantees that every entity's [`GlobalTransform`] is correct once a
/// Bevy frame has run. That is once per frame, after the managed schedule, which is the right
/// place for the renderer and the wrong place for a C# system that wants to *read* a world
/// position in the same frame another system wrote the local one. This is the answer to that: add
/// it to the schedule between the two and the reader sees current values.
///
/// It is also what a game with no Bevy frame at all - a dedicated server driving only the managed
/// schedule - uses to get world transforms resolved.
///
/// # It is the thorough form, not the cheap one
///
/// Upstream's `propagate_transforms_for`, which walks each matching entity's ancestors and
/// recomputes from scratch. There is no change detection in it: it costs the whole hierarchy every
/// time it runs, where `PostUpdate` skips subtrees nothing moved. That is the trade being made by
/// asking for an answer earlier than the frame naturally produces one, and it is why this has a
/// different name from the system it replaced rather than the same one.
///
/// Running it does not replace the `PostUpdate` pass. That pass still runs, finds nothing dirty,
/// and does nothing.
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
