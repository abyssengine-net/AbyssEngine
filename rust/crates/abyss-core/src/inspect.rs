//! Looking at a world: what entities exist, what they carry, and what is inside it.
//!
//! The frame-loop boundaries are bulk: a query resolves once for half a million rows, a command
//! buffer carries ten thousand spawns, a frame of interface crosses as one array. An inspector
//! looks at one entity, a few components and a few dozen fields a frame, and asks what a query
//! never does: which components, what they are called, where their fields are. So this is the
//! per-item path on purpose; a dozen crossings a frame is nothing next to drawing the panel.
//!
//! # Reading is bytes; writing is not
//!
//! Reading copies a component's bytes out in one crossing for the caller to decode the fields it
//! was told about, which is safe for anything. Writing is not, because not every component is
//! plain data: `Mesh3d` holds a reference-counted handle, `Children` a `Vec`, and an `Entity` is a
//! niche-optimized integer where not every bit pattern is valid, so writing arbitrary bytes over
//! them is undefined behavior reachable from a text box. A write is accepted in exactly two cases:
//!
//! - the component was registered through [`crate::ComponentSpec`], whose contract is already
//!   "blittable, no heap ownership, no destructor", so every bit pattern is valid;
//! - or the write lies entirely inside a field the engine described, one of eight primitive kinds
//!   where every bit pattern is valid; an entity, described so C# can read one
//!   (`FieldKind::Entity`), is the one field kind never written.
//!
//! Everything else is refused. That is narrower than "has no destructor" on purpose: no destructor
//! does not mean no invariants.
//!
//! # Names need a Bevy feature
//!
//! `ComponentInfo::name` returns a `DebugName`, which holds nothing unless `bevy_ecs`'s `debug`
//! feature is on; otherwise every component is called `<Enable the debug feature to see the name>`
//! (bevy_utils 0.20.1, `src/debug_info.rs:11`). An inspector cannot work without names, so the
//! engine enables it, which also improves every panic and conflict report.

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::world::World;

use crate::error::{AbyssError, AbyssResult};
use crate::layout::{FieldDescriptor, FieldKind};

/// One entity, as a list of them crosses the boundary.
///
/// `#[repr(C)]`, 48 bytes. The index is carried, not derived, as **Bevy does not promise a
/// structure for `Entity::to_bits`** (bevy_ecs 0.20.1, `src/entity/mod.rs:564`); the index is what
/// a person recognizes an entity by.
///
/// The parent, flags and archetype are here, not in calls of their own, as a tree panel needs them
/// for **every** row; they cost a few bytes a row in a call already walking the world. See
/// [`archetype_components`] for what the archetype is good for.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct EntityRow {
    /// The opaque id, which is what every other call takes.
    pub bits: u64,
    /// The opaque id of this entity's parent, or zero when it has none.
    ///
    /// Zero is not a valid entity - a generation of zero never occurs - so it can mean "no
    /// parent" without a flag of its own.
    pub parent: u64,
    /// The opaque id of the scene this entity is in, or zero when it is in none; see
    /// [`crate::scene`].
    ///
    /// Here for the reason the parent is: a panel that lists entities under their scenes needs the
    /// scene of every row.
    pub scene: u64,
    /// The index, which is short, stable while the entity lives, and worth showing a person.
    pub index: u32,
    /// How many times this index has been reused.
    pub generation: u32,
    /// What kind of entity this is; see [`ENTITY_IS_ENGINE`].
    pub flags: u32,
    /// Which set of components it carries, as a number that means the same set for as long as
    /// the world lives; see [`archetype_components`].
    pub archetype: u32,
    /// Where it comes among its siblings, from zero: its place in its parent's children, or
    /// among the entities with no parent; `u32::MAX` for the engine's own with none, which have no
    /// order. See [`crate::order`].
    pub order: u32,
}

// The row is part of the ABI, so its size is a promise rather than an outcome. The archetype fit
// in the tail padding; the order did not, nor did the scene, and the row is forty-eight bytes
// now, the last four padding.
const _: () = assert!(core::mem::size_of::<EntityRow>() == 48);

/// This entity exists to hold something that is not a thing in the world.
///
/// A Bevy world holds far more entities than a game put in it (four hundred cubes among rows
/// called `CachedExtractRenderAssetSystemState`), and a heuristic for which to hide (a name
/// pattern, a component count) would one day hide a game's own. Upstream marks them, which makes
/// this exact:
///
/// - `IsResource` is on every entity that holds a resource, added by Bevy's own hook (bevy_ecs
///   0.20.1, `src/resource.rs:120`); resources are components on entities in Bevy, which accounts
///   for most of the surprising count.
/// - `SystemIdMarker` is on every entity that holds a registered one-shot system
///   (`src/system/system_registry.rs:67`).
/// - `Observer` is on every entity that holds an observer
///   (`src/observer/distributed_storage.rs:207`).
///
/// Three more mark machinery rather than things in the world:
///
/// - `Window` and `Monitor`, upstream's markers for a system window and a display (bevy_window
///   0.20.1, `src/window.rs:164` and `src/monitor.rs:32`). The editor's own window is one, with
///   editable fields; listed beside the scene, it would be a checkbox away from hiding itself.
/// - [`crate::engine::EngineOwned`], the engine's own marker, on the cameras and surfaces it spawns
///   to draw an interface and the camera an editor's Scene view looks through. See it for why the
///   light it spawns has it too.
///
/// Nothing is removed from the count: a page still reports every entity and the total counts them
/// all, so a panel that hides some can say how many.
pub const ENTITY_IS_ENGINE: u32 = 1 << 0;

/// This entity is a scene: it stands for everything in one, rather than being a thing in the world
/// itself. See [`crate::scene`].
pub const ENTITY_IS_SCENE: u32 = 1 << 1;

/// This entity is in a scene that is loading or unloading, and left out of every query until the
/// scene is shown. See [`crate::scene::Loading`].
pub const ENTITY_IS_LOADING: u32 = 1 << 2;

/// This entity is part of a UI document shown, which is not the scene's: a hierarchy leaves it out,
/// as it leaves out a scene's heading. See [`crate::ui::document`].
pub const ENTITY_IS_UI: u32 = 1 << 3;

/// This entity is an element of a UI document being edited: left out of every query, and shown by a
/// hierarchy only while the document is. See [`crate::ui::canvas`].
pub const ENTITY_IS_DRAFT: u32 = 1 << 4;

/// The component has a Rust type: the engine's, Bevy's or a plugin's.
///
/// **What it decides is who might be watching.** Rust systems see a write through Bevy's change
/// ticks - transform propagation does, and so does whatever a plugin runs over its own
/// components - so a write from C# to one of these has to be published or it did not happen as
/// far as they can tell. A component declared from C# has no Rust type and nothing in Rust that
/// could be watching it.
pub const COMPONENT_IS_RUST: u32 = 1 << 0;

/// A value of the component can be made from bytes: zeroed at a spawn, copied in from a command
/// buffer, or written as a whole row.
///
/// True of everything declared from C#, whose contract is plain data, and of the engine's own
/// components, which it declares plain. Never of Bevy's or a plugin's, whose fields are written
/// one described field at a time and whose values are made by their own types.
pub const COMPONENT_IS_PLAIN_DATA: u32 = 1 << 1;

/// One of the components the engine declares itself, and binds C# mirrors to by name.
pub const COMPONENT_IS_ENGINE: u32 = 1 << 2;

/// Bevy or a plugin works the component out for itself: it is not a person's to set.
///
/// A scene leaves it out and an inspector shows it without letting it be edited. See
/// [`crate::computed`] for which ones, and why the engine has to say.
pub const COMPONENT_IS_COMPUTED: u32 = 1 << 3;

/// The component can be put on an entity with a starting value: zeroes for plain data, the
/// type's own default for anything with a Rust type that registered one.
///
/// What a scene load needs to rebuild a component it did not make from bytes.
pub const COMPONENT_CAN_BE_ADDED: u32 = 1 << 4;

/// The component's table leaves out part of what reflection offered: an enum, a list, a handle,
/// a string.
///
/// A scene that keeps such a component keeps the part it can describe, and the rest comes back
/// as the type's default - which is worth saying out loud rather than finding out.
pub const COMPONENT_IS_PARTIAL: u32 = 1 << 5;

/// A scene writes every field of the component, even one a load would give the same value: its
/// type is marked `#[reflect(SerializeAllFields)]`. See [`crate::implied`].
pub const COMPONENT_SERIALIZES_ALL_FIELDS: u32 = 1 << 6;

/// A list declared from C#: a row holds a header, and the items are read and written through the
/// list calls, never as the component's bytes. See [`crate::list`].
pub const COMPONENT_IS_LIST: u32 = 1 << 7;

/// Fills `out` with a page of the world's entities and returns `(written, total)`.
///
/// # Why it is sorted
///
/// Bevy iterates in archetype order, which changes whenever an entity gains or loses a component,
/// so the list would reorder under the reader. Sorted by index it is stable, at the cost of walking
/// and sorting every entity: **not a per-frame call on a large world**, as Bevy keeps no index in
/// id order.
///
/// # Everything is still reported
///
/// The camera, the light and what Bevy spawns for itself included; each row says **what kind of
/// entity it is** ([`ENTITY_IS_ENGINE`]), so a panel can leave some out and say how many.
pub fn entities(world: &World, skip: u32, out: &mut [EntityRow]) -> (u32, u32) {
    let mut all: Vec<Entity> = world.iter_entities().map(|entity| entity.id()).collect();
    all.sort_unstable_by_key(|entity| entity.index());
    let places = crate::order::positions(world);

    let total = all.len() as u32;
    let mut written = 0;

    for entity in all.into_iter().skip(skip as usize) {
        if written as usize >= out.len() {
            break;
        }

        // Every entity in the sorted list came out of this world a moment ago and nothing has
        // changed it since, so the lookup cannot fail; defaulting rather than unwrapping keeps a
        // panel's worth of rows from being an `expect` in the middle of the engine.
        let found = world.get_entity(entity).ok();

        let parent = found
            .as_ref()
            .and_then(|found| found.get::<ChildOf>())
            .map_or(0, |child| child.parent().to_bits());

        out[written as usize] = EntityRow {
            bits: entity.to_bits(),
            parent,
            scene: found
                .as_ref()
                .and_then(|found| found.get::<crate::scene::InScene>())
                .map_or(0, |member| member.scene().to_bits()),
            index: entity.index().index(),
            generation: entity.generation().to_bits(),
            flags: found.as_ref().map_or(0, kind_of),
            // The empty archetype if the lookup somehow failed, which carries nothing and so
            // answers every question about contents with "no" rather than with somebody else's.
            archetype: found.as_ref().map_or(0, |found| found.archetype().id().index() as u32),
            order: places.get(&entity).copied().unwrap_or(u32::MAX),
        };
        written += 1;
    }

    (written, total)
}

/// What kind of entity this is, by the markers upstream puts on its own bookkeeping.
///
/// `contains` answers `false` for a component type nothing ever registered, which is the right
/// answer and is why this needs no guard: a world with no observers in it has no `Observer`
/// component id, and no entity is one.
fn kind_of(found: &bevy_ecs::world::EntityRef) -> u32 {
    let engine = if is_engine(found) { ENTITY_IS_ENGINE } else { 0 };
    let scene = if found.contains::<crate::scene::Scene>() { ENTITY_IS_SCENE } else { 0 };
    let loading = if found.contains::<crate::scene::Loading>() { ENTITY_IS_LOADING } else { 0 };
    let ui = if found.contains::<crate::ui::DocumentPart>() { ENTITY_IS_UI } else { 0 };
    #[cfg(feature = "ui")]
    let draft = if found.contains::<crate::ui::canvas::UiDraft>() { ENTITY_IS_DRAFT } else { 0 };
    // A draft is a document being edited, which a game built without the interface has none of.
    #[cfg(not(feature = "ui"))]
    let draft = 0;
    engine | scene | loading | ui | draft
}

/// Whether an entity is the engine's own bookkeeping rather than anything of the game's; see
/// [`kind_of`]. Also what a snapshot leaves alone (see `crate::snapshot`).
pub(crate) fn is_engine(found: &bevy_ecs::world::EntityRef) -> bool {
    found.contains::<bevy_ecs::resource::IsResource>()
        || found.contains::<bevy_ecs::system::SystemIdMarker>()
        || found.contains::<bevy_ecs::observer::Observer>()
        || found.contains::<bevy_window::Window>()
        || found.contains::<bevy_window::Monitor>()
        || found.contains::<crate::engine::EngineOwned>()
        // A gamepad, which keeps its settings when it is unplugged (bevy_input 0.20.1,
        // `src/gamepad.rs:1542-1545`).
        || found.contains::<bevy_input::gamepad::GamepadSettings>()
        // A picture asked of the renderer, which Bevy despawns once it is taken (bevy_render
        // 0.20.1, `src/view/window/screenshot.rs`): an editor's screenshot or thumbnail.
        || found.contains::<bevy_render::view::screenshot::Screenshot>()
}

/// The components an entity carries, by id, in a stable order.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] if the entity is gone or never existed.
pub fn components_of(world: &World, entity: Entity) -> AbyssResult<Vec<u32>> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    let mut components: Vec<u32> =
        found.archetype().components().iter().map(|id| id.index() as u32).collect();

    // Archetype order is Bevy's business and is not stable across worlds or versions; an
    // inspector's list of components should not shuffle because an unrelated entity was spawned.
    components.sort_unstable();
    Ok(components)
}

/// The components every entity in one archetype has, by id, in the order [`components_of`] uses;
/// `None` if the number names no archetype this world has built.
///
/// For finding entities by what they carry: asking [`components_of`] per row would put a crossing
/// on every listed entity on every capture. But an archetype is a set of components, and every
/// entity with the same set is in the same one, so a row names its archetype for free (see
/// [`EntityRow::archetype`]) and a caller asks this once per archetype, of which a world has tens
/// where it has thousands of entities.
///
/// Two upstream facts, both in bevy_ecs 0.20.1, make the answer permanent for the world's life,
/// so a caller may ask once:
///
/// - Archetypes are never removed: they live in a `Vec` that is only pushed to
///   (`src/archetype.rs:932`), the number being the index (`src/archetype.rs:118`); even
///   `World::clear_entities` empties them rather than dropping them (`src/archetype.rs:948`).
/// - An archetype's components never change: they are an `ImmutableSparseSet`
///   (`src/archetype.rs:393`), and an entity gaining a component moves to another archetype.
///
/// The number means nothing in another world, as upstream notes on `ArchetypeId`
/// (`src/archetype.rs:80`), so it never goes into a file.
pub fn archetype_components(world: &World, archetype: u32) -> Option<Vec<u32>> {
    let found =
        world.archetypes().get(bevy_ecs::archetype::ArchetypeId::new(archetype as usize))?;

    let mut components: Vec<u32> = found.components().iter().map(|id| id.index() as u32).collect();

    components.sort_unstable();
    Some(components)
}

/// What a component is called, as short a name as Bevy will give.
///
/// The full name is a Rust path - `bevy_transform::components::transform::Transform` - which is
/// right for a log line and wrong for a label two hundred pixels wide. See the module docs for why
/// this is empty without `bevy_ecs`'s `debug` feature.
pub fn component_name(world: &World, component: u32) -> Option<String> {
    let info = world.components().get_info(ComponentId::new(component as usize))?;
    Some(info.name().shortname().to_string())
}

/// How big one value of a component is.
pub fn component_size(world: &World, component: u32) -> Option<u32> {
    let info = world.components().get_info(ComponentId::new(component as usize))?;
    Some(info.layout().size() as u32)
}

/// Copies one entity's component into `out` and returns how many bytes were written.
///
/// Safe for any component, because what comes out is bytes and nothing here turns them back into
/// a value. What the caller may *interpret* is whatever it has a field table for.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] if the entity is gone, [`AbyssError::ComponentNotRegistered`] if
/// the id names nothing, [`AbyssError::ComponentNotPresent`] if the entity does not carry it, and
/// [`AbyssError::InvalidLayout`] if `out` is smaller than the component.
pub fn read_component(
    world: &World,
    entity: Entity,
    component: u32,
    out: &mut [u8],
) -> AbyssResult<u32> {
    let id = ComponentId::new(component as usize);
    let size =
        component_size(world, component).ok_or(AbyssError::ComponentNotRegistered(component))?;

    if out.len() < size as usize {
        return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: size });
    }

    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    let value = found
        .get_by_id(id)
        .map_err(|_| AbyssError::ComponentNotPresent { entity: entity.to_bits(), component })?;

    // SAFETY: `value` points at one whole component of this id, which `ComponentInfo` says is
    // `size` bytes; `out` was checked to be at least that long, and the two cannot overlap because
    // `out` is the caller's buffer and this is Bevy's storage.
    unsafe {
        core::ptr::copy_nonoverlapping(value.as_ptr(), out.as_mut_ptr(), size as usize);
    }

    Ok(size)
}

/// Whether a write of `len` bytes at `offset` is one the engine is willing to make.
///
/// See the module docs: plain data by contract, or inside a described field. `fields` is the
/// component's field table when it has one.
pub fn check_write(
    component: u32,
    size: u32,
    offset: u32,
    len: u32,
    plain_data: bool,
    fields: Option<&[FieldDescriptor]>,
) -> AbyssResult<()> {
    let end = offset.checked_add(len).ok_or(AbyssError::ComponentNotWritable(component))?;
    if end > size {
        return Err(AbyssError::InvalidLayout { size: end, align: size });
    }

    if plain_data {
        return Ok(());
    }

    let Some(fields) = fields else {
        return Err(AbyssError::ComponentNotWritable(component));
    };

    // Inside *one* field rather than merely inside the union of them: the gap between two fields
    // is padding, and padding in a `#[repr(Rust)]` type is the compiler's to use. And not an
    // entity's: one is read, never written (`FieldKind::Entity`).
    let inside = fields.iter().any(|field| {
        field.kind != FieldKind::Entity
            && offset >= field.offset
            && end <= field.offset + field.size()
    });

    if inside { Ok(()) } else { Err(AbyssError::ComponentNotWritable(component)) }
}

/// Writes `bytes` into one entity's component at `offset`, and publishes the change.
///
/// The caller must have gone through [`check_write`]; this does the mechanics.
///
/// A component can declare that it is never changed in place, only replaced, so that its hooks
/// hear every change (bevy_ecs 0.20.1, `src/component/mod.rs:698-711`); a slider's value is one
/// (bevy_ui_widgets 0.20.1, `src/slider.rs:126-131`). Loads and the Inspector still write a field
/// at a time, so such a component is copied, the copy written, and the copy inserted in its place,
/// as Bevy's own `insert` would. This is allowed only for components whose values have no drop to
/// run, so the copy shares nothing; others are refused.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] or [`AbyssError::ComponentNotPresent`];
/// [`AbyssError::ComponentNotWritable`] for an immutable component that owns its contents.
pub fn write_component(
    world: &mut World,
    entity: Entity,
    component: u32,
    offset: u32,
    bytes: &[u8],
) -> AbyssResult<()> {
    let id = ComponentId::new(component as usize);
    let info = world
        .components()
        .get_info(id)
        .map(|info| (info.mutable(), info.layout(), info.drop().is_some()));
    if let Some((false, layout, owns)) = info {
        return replace_component(world, entity, (id, component), layout, owns, offset, bytes);
    }
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    let value = found
        .get_mut_by_id(id)
        .map_err(|_| AbyssError::ComponentNotPresent { entity: entity.to_bits(), component })?;

    // `into_inner` marks the component changed, which is the whole reason to go through Bevy's
    // accessor rather than at the storage directly: a transform edited in an inspector has to be
    // visible to the propagation that draws it, exactly as one written by a system does.
    let target = value.into_inner();

    // SAFETY: `target` points at one whole component, and the caller checked through `check_write`
    // that `offset + bytes.len()` is inside it and that every bit pattern written is valid for
    // what lives there. The two regions cannot overlap: one is the caller's buffer.
    unsafe {
        core::ptr::copy_nonoverlapping(
            bytes.as_ptr(),
            target.as_ptr().add(offset as usize),
            bytes.len(),
        );
    }

    Ok(())
}

/// Copies one entity's component into `out`, which is at least its size: whether the entity is
/// there and carries it, `out` left as it was where not. What a game's code reads another entity
/// with, which asks often and of entities that may be gone, so neither is an error.
///
/// # Errors
///
/// [`AbyssError::ComponentNotRegistered`] for an id that names nothing, and
/// [`AbyssError::InvalidLayout`] for `out` smaller than the component.
pub fn get_component(
    world: &World,
    entity: Option<Entity>,
    component: u32,
    out: &mut [u8],
) -> AbyssResult<bool> {
    let size =
        component_size(world, component).ok_or(AbyssError::ComponentNotRegistered(component))?;
    if out.len() < size as usize {
        return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: size });
    }

    let Some(value) = entity
        .and_then(|entity| world.get_entity(entity).ok())
        .and_then(|found| found.get_by_id(ComponentId::new(component as usize)).ok())
    else {
        return Ok(false);
    };

    // SAFETY: `value` points at one whole component of this id, `size` bytes as its
    // `ComponentInfo` says; `out` was checked to be at least that long, and the two cannot overlap
    // because `out` is the caller's buffer and this is Bevy's storage.
    unsafe {
        core::ptr::copy_nonoverlapping(value.as_ptr(), out.as_mut_ptr(), size as usize);
    }
    Ok(true)
}

/// What of a component a whole value is written into, as [`set_component`] writes one: all of it,
/// for one plain data; each field an engine's table describes, for one every bit pattern of
/// whose fields is valid; nothing for any other.
pub enum Settable<'a> {
    /// Every byte, as a component declared from C# is.
    Whole,
    /// These fields alone, the padding between them left as it is.
    Fields(&'a [crate::layout::FieldDescriptor]),
}

/// Writes `bytes`, one whole value of a component, onto an entity, as [`Settable`] says it may be,
/// published through Bevy's change detection as a system's write is: whether the entity is there
/// and carries it, nothing written where not.
///
/// # Errors
///
/// [`AbyssError::InvalidLayout`] for bytes that are not the component's size.
pub fn set_component(
    world: &mut World,
    entity: Option<Entity>,
    component: u32,
    settable: Settable,
    bytes: &[u8],
) -> AbyssResult<bool> {
    let size =
        component_size(world, component).ok_or(AbyssError::ComponentNotRegistered(component))?;
    if bytes.len() != size as usize {
        return Err(AbyssError::InvalidLayout { size: bytes.len() as u32, align: size });
    }

    let Some(value) = entity
        .and_then(|entity| world.get_entity_mut(entity).ok())
        .and_then(|found| found.into_mut_by_id(ComponentId::new(component as usize)).ok())
    else {
        return Ok(false);
    };

    // `into_inner` marks it changed, as `write_component` says why.
    let target = value.into_inner();
    match settable {
        // SAFETY: `target` points at one whole component, `size` bytes, as `bytes` is, and the
        // caller vouched that any bytes are a valid value of it; the caller's buffer cannot
        // overlap Bevy's storage.
        Settable::Whole => unsafe {
            core::ptr::copy_nonoverlapping(bytes.as_ptr(), target.as_ptr(), bytes.len());
        },
        Settable::Fields(fields) => {
            for field in fields {
                let (start, length) = (field.offset as usize, field.size() as usize);
                // SAFETY: the caller vouched that each field lies inside the component, which
                // `bytes` is the size of, and that every bit pattern is valid for it.
                unsafe {
                    core::ptr::copy_nonoverlapping(
                        bytes.as_ptr().add(start),
                        target.as_ptr().add(start),
                        length,
                    );
                }
            }
        }
    }
    Ok(true)
}

/// Writes `bytes` into a copy of one entity's component that cannot be changed in place, and puts
/// the copy in its place; see [`write_component`].
fn replace_component(
    world: &mut World,
    entity: Entity,
    (id, component): (ComponentId, u32),
    layout: core::alloc::Layout,
    owns: bool,
    offset: u32,
    bytes: &[u8],
) -> AbyssResult<()> {
    if owns {
        return Err(AbyssError::ComponentNotWritable(component));
    }
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let held = found
        .get_by_id(id)
        .map_err(|_| AbyssError::ComponentNotPresent { entity: entity.to_bits(), component })?;
    // A write lies inside a field, so a component written to has a size; see `check_write`.
    if layout.size() == 0 {
        return Ok(());
    }

    // SAFETY: the layout is the component's own and not empty, so the buffer is one whole value's
    // worth, aligned for it; it is filled with the value held, then the caller's bytes inside it,
    // which `check_write` saw land inside one field and be valid there. A value with no drop owns
    // nothing, so the copy shares nothing with the one it replaces. `insert_by_id` moves the value
    // out of the buffer and does not free it, which is left to this, once.
    unsafe {
        let buffer = std::alloc::alloc(layout);
        if buffer.is_null() {
            std::alloc::handle_alloc_error(layout);
        }
        core::ptr::copy_nonoverlapping(held.as_ptr(), buffer, layout.size());
        core::ptr::copy_nonoverlapping(bytes.as_ptr(), buffer.add(offset as usize), bytes.len());
        found.insert_by_id(id, bevy_ptr::OwningPtr::new(core::ptr::NonNull::new_unchecked(buffer)));
        std::alloc::dealloc(buffer, layout);
    }

    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Every row says who its parent is, in the same crossing that listed it.
    ///
    /// A panel drawing a tree needs the parent of every row, and asking one entity at a time would
    /// put an FFI call on each of them every capture - the exact per-item cost this whole boundary
    /// is shaped to avoid.
    #[test]
    fn a_row_carries_its_parent() {
        use bevy_ecs::hierarchy::ChildOf;
        use bevy_transform::components::Transform;

        let mut world = World::new();
        let root = world.spawn(Transform::default()).id();
        let child = world.spawn((Transform::default(), ChildOf(root))).id();

        let mut page = [EntityRow::default(); 8];
        let (written, _) = entities(&world, 0, &mut page);

        let rows = &page[..written as usize];
        let found = |wanted: bevy_ecs::entity::Entity| {
            *rows.iter().find(|row| row.bits == wanted.to_bits()).expect("the entity")
        };

        assert_eq!(found(root).parent, 0, "a root has no parent, and zero is no entity");
        assert_eq!(found(child).parent, root.to_bits());
    }

    /// A resource's entity says it is the engine's, and a game's entity does not.
    ///
    /// **Resources are components on entities in Bevy**, which is where a world's surprising
    /// entity count comes from. The test is that the rule is upstream's own marker rather than a
    /// guess about names or indices - so it counts the difference one resource makes rather than
    /// asserting a total, because a bare Bevy world already has bookkeeping of its own in it.
    #[test]
    fn a_resource_is_an_entity_and_says_so() {
        use bevy_transform::components::Transform;

        #[derive(bevy_ecs::resource::Resource)]
        struct Counter;

        let mut world = World::new();
        let before = engine_entities(&world);

        let mine = world.spawn(Transform::default()).id();
        world.insert_resource(Counter);

        let mut page = [EntityRow::default(); 32];
        let (written, total) = entities(&world, 0, &mut page);
        let rows = &page[..written as usize];

        assert_eq!(engine_entities(&world), before + 1, "the resource, and nothing else");

        let ours = rows.iter().find(|row| row.bits == mine.to_bits()).expect("the entity");
        assert_eq!(ours.flags, 0, "a game's entity is not the engine's bookkeeping");

        // And nothing is hidden: the page lists every entity and the total counts every entity.
        assert_eq!(written, total);
        assert!(total > 1);
    }

    /// An observer and a registered system are the engine's too.
    #[test]
    fn an_observer_and_a_one_shot_system_are_the_engines() {
        use bevy_ecs::message::Message;

        #[derive(Message, bevy_ecs::event::EntityEvent)]
        struct Poke {
            entity: bevy_ecs::entity::Entity,
        }

        let mut world = World::new();
        let before = engine_entities(&world);

        world.add_observer(|_: bevy_ecs::observer::On<Poke>| {});
        world.register_system(|| {});

        assert_eq!(
            engine_entities(&world),
            before + 2,
            "the observer and the system, both named by upstream's own markers",
        );
    }

    /// A window, a display and what the engine spawned to draw an interface are its machinery.
    ///
    /// They are ordinary entities to Bevy, and each carries a mark that says what it stands for.
    /// The scene's camera carries none of them and stays a thing in the world.
    #[test]
    fn a_window_a_display_and_the_engines_own_cameras_are_the_engines() {
        use bevy_transform::components::Transform;

        let mut world = World::new();
        let before = engine_entities(&world);

        world.spawn(bevy_window::Window::default());
        world.spawn(crate::engine::EngineOwned);
        let camera = world.spawn(Transform::default()).id();

        assert_eq!(engine_entities(&world), before + 2);

        let mut page = [EntityRow::default(); 64];
        let (written, _) = entities(&world, 0, &mut page);
        let row = page[..written as usize].iter().find(|row| row.bits == camera.to_bits());
        assert_eq!(row.map(|row| row.flags), Some(0), "the scene's own is not machinery");
    }

    /// How many of a world's entities are its own bookkeeping.
    fn engine_entities(world: &World) -> usize {
        let mut page = [EntityRow::default(); 64];
        let (written, _) = entities(world, 0, &mut page);

        page[..written as usize].iter().filter(|row| row.flags & ENTITY_IS_ENGINE != 0).count()
    }

    /// A field table with a gap in it, standing in for a `#[repr(Rust)]` type's padding.
    fn table() -> Vec<FieldDescriptor> {
        vec![
            FieldDescriptor { name: c"first", offset: 0, kind: FieldKind::F32, count: 1 },
            // A four-byte hole here, which nothing may write into.
            FieldDescriptor { name: c"second", offset: 8, kind: FieldKind::F32, count: 3 },
        ]
    }

    /// A write inside a described field is allowed.
    #[test]
    fn a_write_inside_a_described_field_is_allowed() {
        let fields = table();

        assert!(check_write(1, 20, 0, 4, false, Some(&fields)).is_ok());
        assert!(
            check_write(1, 20, 8, 4, false, Some(&fields)).is_ok(),
            "the array's first element"
        );
        assert!(check_write(1, 20, 16, 4, false, Some(&fields)).is_ok(), "and its last");
        assert!(check_write(1, 20, 8, 12, false, Some(&fields)).is_ok(), "or all of it at once");
    }

    /// A write into padding is refused, because padding is the compiler's.
    #[test]
    fn a_write_into_padding_is_refused() {
        let fields = table();

        assert!(matches!(
            check_write(1, 20, 4, 4, false, Some(&fields)),
            Err(AbyssError::ComponentNotWritable(1))
        ));
    }

    /// A write straddling two fields is refused even though both ends are described.
    ///
    /// It would cross the gap between them, and what is in the gap is not the caller's to decide.
    #[test]
    fn a_write_straddling_two_fields_is_refused() {
        let fields = table();

        assert!(matches!(
            check_write(1, 20, 0, 12, false, Some(&fields)),
            Err(AbyssError::ComponentNotWritable(1))
        ));
    }

    /// A component with no field table cannot be written unless it is plain data by contract.
    #[test]
    fn an_undescribed_component_is_refused_unless_it_is_plain_data() {
        assert!(matches!(
            check_write(7, 16, 0, 4, false, None),
            Err(AbyssError::ComponentNotWritable(7))
        ));

        assert!(check_write(7, 16, 0, 4, true, None).is_ok());
        assert!(check_write(7, 16, 0, 16, true, None).is_ok(), "all of it, for plain data");
    }

    /// A write past the end of the component is refused whatever the gate says.
    #[test]
    fn a_write_past_the_end_is_refused() {
        assert!(matches!(
            check_write(7, 16, 12, 8, true, None),
            Err(AbyssError::InvalidLayout { .. })
        ));

        assert!(
            check_write(7, 16, u32::MAX, 8, true, None).is_err(),
            "and an offset that overflows rather than wrapping into range",
        );
    }

    // ------------------------------------------------------------------------------------------
    // Against a real world
    // ------------------------------------------------------------------------------------------

    use crate::component::ComponentSpec;
    use crate::engine::{GlobalTransform, Transform};
    use crate::world::AbyssWorld;

    /// Component names arrive, which is what `bevy_ecs`'s `debug` feature buys.
    ///
    /// The failure without it is not an error: every component is called
    /// `<Enable the debug feature to see the name>`, and an inspector renders a column of them.
    /// Pinning it here makes a dropped feature a test failure rather than a screenshot somebody
    /// eventually looks at.
    #[test]
    fn components_know_what_they_are_called() {
        let mut world = AbyssWorld::new();
        let transform = world.engine_component("Transform").expect("an engine component");

        assert_eq!(world.component_name(transform.id).as_deref(), Some("Transform"));

        let spec = ComponentSpec::new("Velocity", 12, 4);
        let id = world.register_component(&spec).expect("a well-formed component");
        assert_eq!(world.component_name(id).as_deref(), Some("Velocity"));
    }

    /// An entity reports the components it carries, and stops reporting one it loses.
    #[test]
    fn an_entity_reports_what_it_carries() {
        let mut world = AbyssWorld::new();
        let transform = world.engine_component("Transform").expect("an engine component");
        let global = world.engine_component("GlobalTransform").expect("an engine component");

        let entity =
            world.bevy_world_mut().spawn((Transform::default(), GlobalTransform::default())).id();

        let components = world.components_of(entity.to_bits()).expect("a live entity");
        assert!(components.contains(&transform.id));
        assert!(components.contains(&global.id));

        // Sorted, so an inspector's list does not shuffle when the world changes shape.
        let mut sorted = components.clone();
        sorted.sort_unstable();
        assert_eq!(components, sorted);
    }

    /// An entity that does not exist is an error rather than an empty list.
    #[test]
    fn a_missing_entity_is_reported_rather_than_empty() {
        let mut world = AbyssWorld::new();
        let entity = world.bevy_world_mut().spawn(Transform::default()).id();
        world.bevy_world_mut().despawn(entity);

        assert!(matches!(
            world.components_of(entity.to_bits()),
            Err(AbyssError::EntityNotFound(_))
        ));
    }

    /// The world's entities can be paged, and the pages are consistent with the total.
    /// A component nothing else in these tests carries, so an entity with one is findable.
    #[derive(bevy_ecs::component::Component)]
    struct Spin;

    /// The archetype a world's listing puts an entity in.
    fn archetype_of(world: &AbyssWorld, entity: Entity) -> u32 {
        let mut page = vec![EntityRow::default(); 1024];
        let (written, _) = world.entities(0, &mut page);

        page[..written as usize]
            .iter()
            .find(|row| row.bits == entity.to_bits())
            .expect("the entity is listed")
            .archetype
    }

    /// A row names what its entity carries, and the name answers what `components_of` answers.
    ///
    /// **The point is the second half.** The number costs nothing - it is in the tail padding of a
    /// row that was already crossing - and it is only worth carrying because one question per
    /// archetype gives the same answer as one question per entity, which is the difference between
    /// a search that crosses tens of times and one that crosses thousands.
    #[test]
    fn a_row_names_what_its_entity_carries() {
        let mut world = AbyssWorld::new();
        let plain = world.bevy_world_mut().spawn(Transform::default()).id();
        let spinning = world.bevy_world_mut().spawn((Transform::default(), Spin)).id();
        let also = world.bevy_world_mut().spawn((Transform::default(), Spin)).id();

        // The same components are the same number, and different ones are a different number.
        assert_eq!(archetype_of(&world, spinning), archetype_of(&world, also));
        assert_ne!(archetype_of(&world, plain), archetype_of(&world, spinning));

        let carried = world.archetype_components(archetype_of(&world, spinning)).expect("built");
        assert_eq!(carried, world.components_of(spinning.to_bits()).expect("a live entity"));

        let spin = world
            .bevy_world()
            .components()
            .component_id::<Spin>()
            .expect("registered by the spawn")
            .index() as u32;

        assert!(carried.contains(&spin));
        assert!(
            !world
                .archetype_components(archetype_of(&world, plain))
                .expect("built")
                .contains(&spin),
            "and the entity without one is in an archetype without one",
        );
    }

    /// Gaining a component moves an entity to another archetype; it does not change the one it
    /// was in.
    ///
    /// **This is what makes the answer safe to keep.** A caller that asked about an archetype once
    /// and cached it would be wrong the moment an archetype could change under it; what upstream
    /// does instead is move the entity, so the old number still means exactly what it meant.
    #[test]
    fn gaining_a_component_moves_the_entity_rather_than_changing_the_archetype() {
        let mut world = AbyssWorld::new();
        let entity = world.bevy_world_mut().spawn(Transform::default()).id();

        let before = archetype_of(&world, entity);
        let carried = world.archetype_components(before).expect("built");

        world.bevy_world_mut().entity_mut(entity).insert(Spin);
        let after = archetype_of(&world, entity);

        assert_ne!(before, after, "the row names a different set now");
        assert_eq!(
            world.archetype_components(before).expect("still built"),
            carried,
            "and the set it used to name is the set it always named",
        );

        // Emptying an archetype does not unbuild it, so a number stays answerable when the last
        // entity carrying that set has gone.
        world.bevy_world_mut().despawn(entity);
        assert_eq!(
            world.archetype_components(after).expect("still built").len(),
            carried.len() + 1
        );
    }

    /// A number no archetype has is an error, and the empty archetype is always there.
    #[test]
    fn an_archetype_nobody_built_is_an_error_rather_than_empty() {
        let world = AbyssWorld::new();

        assert!(matches!(
            world.archetype_components(u32::MAX),
            Err(AbyssError::ArchetypeNotFound(u32::MAX))
        ));

        // Upstream's `ArchetypeId::EMPTY`, which every world builds first and which carries
        // nothing - the answer a row falls back to, and the right one to fall back to.
        assert_eq!(world.archetype_components(0).expect("always built"), Vec::<u32>::new());
    }

    #[test]
    fn entities_can_be_paged() {
        let mut world = AbyssWorld::new();
        for _ in 0..10 {
            world.bevy_world_mut().spawn(Transform::default());
        }

        let mut page = [EntityRow::default(); 4];
        let (written, total) = world.entities(0, &mut page);

        assert_eq!(written, 4);
        assert!(total >= 10, "the world's own entities are reported too");

        let first = page;
        let (written, _) = world.entities(4, &mut page);
        assert_eq!(written, 4);
        assert!(
            first.iter().all(|entity| !page.contains(entity)),
            "a later page does not repeat an earlier one",
        );

        // Past the end is empty rather than an error: a list that scrolled too far is ordinary.
        let (written, _) = world.entities(total + 100, &mut page);
        assert_eq!(written, 0);
    }

    /// A transform reads back as the bytes its field table describes.
    ///
    /// The point is that nothing here knows where `translation` is. The offset comes from the
    /// engine's own table, which came from the compiler - and on this build the answer is 16
    /// rather than 0, because rustc hoisted the quaternion to the front.
    #[test]
    fn a_transform_reads_back_through_its_field_table() {
        let mut world = AbyssWorld::new();
        let component = world.engine_component("Transform").expect("an engine component");

        let entity = world.bevy_world_mut().spawn(Transform::from_xyz(1.5, -2.5, 3.5)).id();

        let mut bytes = vec![0u8; component.size as usize];
        let written = world
            .read_component(entity.to_bits(), component.id, &mut bytes)
            .expect("a live entity");
        assert_eq!(written, component.size);

        let field = component
            .fields
            .iter()
            .find(|field| field.name.to_str() == Ok("translation.x"))
            .expect("a described translation");

        let at = field.offset as usize;
        let x = f32::from_ne_bytes(bytes[at..at + 4].try_into().expect("four bytes"));
        assert_eq!(x, 1.5);
    }

    /// A field written through the inspector reaches the component and propagates.
    ///
    /// Propagation is the half that matters: Bevy's is driven by change ticks, so a write that
    /// did not publish one would move nothing and say nothing. Going through Bevy's own accessor
    /// is what makes that automatic.
    #[test]
    fn a_written_field_reaches_the_component_and_propagates() {
        let mut world = AbyssWorld::new();
        let component = world.engine_component("Transform").expect("an engine component");

        let entity =
            world.bevy_world_mut().spawn((Transform::default(), GlobalTransform::default())).id();

        assert!(world.update_bevy().expect("a frame"));
        assert_eq!(
            world.bevy_world().get::<GlobalTransform>(entity).expect("a global").translation().x,
            0.0
        );

        let field = component
            .fields
            .iter()
            .find(|field| field.name.to_str() == Ok("translation.x"))
            .expect("a described translation");

        world
            .write_component(entity.to_bits(), component.id, field.offset, &7.25f32.to_ne_bytes())
            .expect("a described field");

        assert_eq!(
            world.bevy_world().get::<Transform>(entity).expect("a transform").translation.x,
            7.25
        );

        assert!(world.update_bevy().expect("a frame"));
        assert_eq!(
            world.bevy_world().get::<GlobalTransform>(entity).expect("a global").translation().x,
            7.25
        );
    }

    /// A component registered as plain data can be written anywhere inside it.
    #[test]
    fn a_plain_data_component_can_be_written_whole() {
        let mut world = AbyssWorld::new();
        let spec = ComponentSpec::new("Velocity", 12, 4);
        let id = world.register_component(&spec).expect("a well-formed component");

        assert!(world.is_plain_data_component(id));
        assert!(!world.is_plain_data_component(
            world.engine_component("Transform").expect("an engine component").id
        ));
    }

    /// A component the engine neither described nor registered cannot be written.
    ///
    /// `ChildOf` holds an `Entity`, which is a niche-optimized integer: not every bit pattern is a
    /// valid value, so writing bytes over one is undefined behavior reached from a text box.
    #[test]
    fn a_component_the_engine_cannot_vouch_for_is_not_writable() {
        let mut world = AbyssWorld::new();
        let parent = world.bevy_world_mut().spawn(Transform::default()).id();
        let child = world
            .bevy_world_mut()
            .spawn((Transform::default(), bevy_ecs::hierarchy::ChildOf(parent)))
            .id();

        let components = world.components_of(child.to_bits()).expect("a live entity");
        let transform = world.engine_component("Transform").expect("an engine component");

        let other = components
            .iter()
            .copied()
            .find(|id| *id != transform.id && world.engine_component_by_id(*id).is_none())
            .expect("the child carries something the engine does not describe");

        assert!(matches!(
            world.write_component(child.to_bits(), other, 0, &[0u8; 4]),
            Err(AbyssError::ComponentNotWritable(_))
        ));

        // Reading it is still fine, because bytes are bytes and nothing turns them back.
        let size = world.component_size(other).expect("a registered component");
        let mut bytes = vec![0u8; size as usize];
        assert!(world.read_component(child.to_bits(), other, &mut bytes).is_ok());
    }

    /// A parent is described, so a system can read it, and is still never written: `ChildOf`'s
    /// one field is an entity at the start of it, and the gate refuses a write there of any length.
    #[test]
    fn a_parent_is_read_and_never_written() {
        let mut world = AbyssWorld::new();
        let parent = world.bevy_world_mut().spawn(Transform::default()).id();
        let child = world
            .bevy_world_mut()
            .spawn((Transform::default(), bevy_ecs::hierarchy::ChildOf(parent)))
            .id();
        let id = world
            .bevy_world()
            .component_id::<bevy_ecs::hierarchy::ChildOf>()
            .expect("a registered parent")
            .index() as u32;

        let fields = world.component_fields(id).expect("described through reflection");
        assert_eq!(fields.len(), 1);
        assert_eq!(
            (fields[0].name.to_str().unwrap(), fields[0].offset, fields[0].kind, fields[0].count),
            ("0", 0, FieldKind::Entity, 1)
        );

        let mut bytes = [0u8; 8];
        world.read_component(child.to_bits(), id, &mut bytes).expect("read");
        assert_eq!(u64::from_ne_bytes(bytes), parent.to_bits(), "the number C# knows it by");

        for len in [1, 4, 8] {
            assert!(matches!(
                world.write_component(child.to_bits(), id, 0, &bytes[..len]),
                Err(AbyssError::ComponentNotWritable(_))
            ));
        }
        assert_eq!(
            world.bevy_world().get::<bevy_ecs::hierarchy::ChildOf>(child).unwrap().0,
            parent
        );
    }

    /// A parent is described before any entity has one: what reads parents is built first.
    #[test]
    fn a_parent_is_described_before_anything_has_one() {
        let mut world = AbyssWorld::new();
        let id = world.bevy_world_mut().register_component::<bevy_ecs::hierarchy::ChildOf>().index()
            as u32;

        let fields = world.component_fields(id).expect("described from a placeholder");
        assert_eq!((fields.len(), fields[0].kind), (1, FieldKind::Entity));
    }

    /// A write inside an entity field is refused while one beside it is not.
    #[test]
    fn an_entity_field_is_never_inside_a_write() {
        let fields = [
            FieldDescriptor { name: c"target", offset: 0, kind: FieldKind::Entity, count: 1 },
            FieldDescriptor { name: c"weight", offset: 8, kind: FieldKind::F32, count: 1 },
        ];

        assert!(matches!(
            check_write(1, 16, 0, 8, false, Some(&fields)),
            Err(AbyssError::ComponentNotWritable(1))
        ));
        assert!(check_write(1, 16, 8, 4, false, Some(&fields)).is_ok());
    }

    /// A component C# declared can name its own fields, and nothing downstream can tell.
    ///
    /// This is the whole feature in one test. The engine has no Rust type for `Velocity`, so
    /// nothing here could have used `offset_of!`; the offsets arrived across the boundary from the
    /// compiler that does know the struct. What comes back out is the same `FieldDescriptor` an
    /// engine component produces, through the same call.
    #[test]
    fn a_declared_component_describes_itself() {
        use crate::layout::DeclaredField;

        let mut world = AbyssWorld::new();
        let spec = ComponentSpec::new("Velocity", 16, 4);
        let fields = [
            DeclaredField { name: "linear".into(), offset: 0, kind: FieldKind::F32, count: 3 },
            DeclaredField { name: "damping".into(), offset: 12, kind: FieldKind::F32, count: 1 },
        ];

        let id = world.register_component_described(&spec, &fields).expect("a sound table");
        let described = world.component_fields(id).expect("a table");

        assert_eq!(described.len(), 2);
        assert_eq!(described[0].name, c"linear");
        assert_eq!(described[0].count, 3);
        assert_eq!(described[1].offset, 12);
    }

    /// A declared field running past the end of its component is refused at registration.
    ///
    /// The engine cannot check that a field is *where* it was said to be - it does not know the
    /// managed struct - so it checks the part a wrong answer makes checkable. A generator bug then
    /// fails loudly at startup instead of quietly reporting a neighboring field's bytes forever.
    #[test]
    fn a_field_table_that_does_not_fit_is_refused() {
        use crate::layout::DeclaredField;

        let mut world = AbyssWorld::new();
        let spec = ComponentSpec::new("Velocity", 8, 4);
        let fields =
            [DeclaredField { name: "linear".into(), offset: 0, kind: FieldKind::F32, count: 3 }];

        assert!(matches!(
            world.register_component_described(&spec, &fields),
            Err(AbyssError::InvalidFieldTable(_))
        ));
    }

    /// Describing a component does not narrow what may be written into it.
    ///
    /// The gate asks two questions - is this plain data by contract, and is the write inside a
    /// described field - and either passing is enough. A declared component answers yes to the
    /// first whatever its table says, so adding names cannot take away an edit that worked before.
    #[test]
    fn describing_a_component_does_not_narrow_what_may_be_written() {
        use crate::layout::DeclaredField;

        let mut world = AbyssWorld::new();
        let spec = ComponentSpec::new("Velocity", 16, 4);
        let fields =
            [DeclaredField { name: "linear".into(), offset: 0, kind: FieldKind::F32, count: 3 }];
        let id = world.register_component_described(&spec, &fields).expect("a sound table");

        // Byte 15 is outside every described field and inside the component.
        assert!(check_write(id, 16, 15, 1, true, world.component_fields(id)).is_ok());
    }

    /// Asking an entity for a component it does not carry says so.
    ///
    /// Registered rather than reached for: `Transform` requires `GlobalTransform`, so an entity
    /// spawned with one has both, and picking an engine component here would test nothing.
    #[test]
    fn a_component_the_entity_does_not_have_is_reported() {
        let mut world = AbyssWorld::new();
        let spec = ComponentSpec::new("Velocity", 12, 4);
        let absent = world.register_component(&spec).expect("a well-formed component");
        let entity = world.bevy_world_mut().spawn(Transform::default()).id();

        let mut bytes = vec![0u8; 12];
        assert!(matches!(
            world.read_component(entity.to_bits(), absent, &mut bytes),
            Err(AbyssError::ComponentNotPresent { .. })
        ));

        assert!(matches!(
            world.write_component(entity.to_bits(), absent, 0, &[0u8; 4]),
            Err(AbyssError::ComponentNotPresent { .. })
        ));
    }

    /// A component that is never changed in place is replaced by a copy with the field written, and
    /// heard as Bevy's own `insert` is; one that owns what it holds is refused rather than copied.
    #[test]
    fn a_component_never_changed_in_place_is_replaced_by_a_copy_written() {
        use bevy_ecs::prelude::{Component, Insert, On, ResMut, Resource};

        #[derive(Component, Clone, Copy)]
        #[component(immutable)]
        struct Level(u32, f32);

        #[derive(Component)]
        #[component(immutable)]
        struct Label(String);

        #[derive(Resource, Default)]
        struct Heard(u32);

        let mut world = World::new();
        world.init_resource::<Heard>();
        world.add_observer(|_: On<Insert<Level>>, mut heard: ResMut<Heard>| heard.0 += 1);
        let entity = world.spawn((Level(3, 0.5), Label("kept".to_string()))).id();
        world.resource_mut::<Heard>().0 = 0;

        let level = world.component_id::<Level>().expect("a registered level").index() as u32;
        let offset = core::mem::offset_of!(Level, 1) as u32;
        write_component(&mut world, entity, level, offset, &2.5f32.to_ne_bytes())
            .expect("a copy written");
        let now = world.get::<Level>(entity).expect("a level");
        assert_eq!((now.0, now.1), (3, 2.5), "the field written, the other kept");
        assert_eq!(world.resource::<Heard>().0, 1, "and heard as an insert is");

        let label = world.component_id::<Label>().expect("a registered label").index() as u32;
        assert!(matches!(
            write_component(&mut world, entity, label, 0, &[0u8; 8]),
            Err(AbyssError::ComponentNotWritable(_))
        ));
        assert_eq!(world.get::<Label>(entity).expect("a label").0, "kept");
    }
}
