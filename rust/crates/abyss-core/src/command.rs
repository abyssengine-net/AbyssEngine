//! Deferred structural changes from inside a running system: spawning and despawning entities,
//! and adding or removing components.
//!
//! # Why deferred
//!
//! A system holds raw pointers into Bevy's table columns. Each of these changes moves entities
//! between tables and can reallocate columns, so performing one during a system would invalidate
//! the spans it is iterating, and those of every system running alongside it. The version stamp
//! would catch the later use, but only after the damage. So commands are recorded, and the engine
//! applies the buffer where no chunk pointer is outstanding: the end of a frame.
//!
//! # Built on the caller's side
//!
//! Recording each command through the FFI would put a boundary crossing on every spawn, the
//! per-item cost the engine is designed to avoid: a thousand projectiles would cost a thousand
//! crossings. Instead the caller encodes commands into its own memory and hands the whole buffer
//! over in one call.
//!
//! # Buffer layout
//!
//! An array of [`CommandHeader`]s and one contiguous data blob they index into. Component values
//! are column-major (every `Position` of the batch, then every `Velocity`), the shape a chunk has,
//! so the caller fills them through spans instead of interleaving writes.
//!
//! Column starts are aligned up to each component's alignment. Both sides compute this
//! independently, so [`column_offsets`](ArchetypeSpec::column_offsets) is the one definition of
//! it, and the round-trip tests prove the two agree.
//!
//! # Entity ids
//!
//! How strict a command is depends on who chose the id. A spawn's ids came from the engine,
//! reserved for the caller, so a malformed or already-live one means something went wrong, and
//! the whole buffer is rejected before anything applies. Every other command names an entity the
//! caller found somewhere (a query, an earlier frame, another system's message), which another
//! system may legitimately have despawned earlier in the frame. So those commands skip ids that
//! no longer name a live entity and report how many took effect in the [`CommandOutcome`],
//! instead of failing the frame over ordinary gameplay.

use core::ptr::NonNull;

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ptr::OwningPtr;

use crate::error::{AbyssError, AbyssResult};
use crate::list::ListHeader;
use crate::world::AbyssWorld;

/// What a recorded command does.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum CommandKind {
    /// Create `count` entities of an archetype, taking their initial values from the data blob.
    Spawn = 0,
    /// Remove `count` entities, whose ids are in the data blob as packed `u64`s.
    Despawn = 1,
    /// Give `count` existing entities the archetype's components, with values from the data blob.
    ///
    /// The payload has exactly the same shape as a spawn's - ids first, then column-major values -
    /// because it is the same question asked of an entity that already exists.
    AddComponents = 2,
    /// Take the archetype's components away from `count` existing entities, whose ids are in the
    /// data blob as packed `u64`s.
    RemoveComponents = 3,
    /// Make `count` entities children of others.
    ///
    /// The payload is `count` child ids followed by `count` parent ids, keeping the "ids first"
    /// shape every other command has. Applied by inserting Bevy's `ChildOf`, so its relationship
    /// hooks maintain the parent's `Children`, and `bevy_transform`'s `mark_dirty_trees` sees
    /// `Changed<ChildOf>` and `RemovedComponents<ChildOf>` for propagation.
    SetParent = 4,
    /// Detach `count` entities from their parents, whose ids are in the data blob as packed
    /// `u64`s. An entity with no parent is left alone.
    ClearParent = 5,
    /// Give `count` entities a mesh and a material, by the ids the engine handed the caller.
    ///
    /// The payload is `count` entity ids, then `count` mesh ids and `count` material ids, all
    /// `u64` - the same "ids first" shape, with the assets following.
    ///
    /// It has a command kind of its own rather than going through [`Self::AddComponents`] because
    /// the components being inserted carry `Handle`s, which are not bytes a caller can supply:
    /// see [`crate::asset`] for why that is a different kind of thing rather than a wider one.
    SetMesh = 6,
    /// Give `count` entities a material, leaving their meshes as they are.
    ///
    /// The payload is `count` entity ids, then `count` material ids, all `u64`. What a copy of a
    /// material is for: one of many entities drawn with a surface gets one of its own.
    SetMaterial = 7,
    /// Put `count` entities, and everything under each, in a scene, or in none.
    ///
    /// The payload is `count` entity ids, then `count` scene ids, all `u64`, zero for no scene.
    /// Applied by inserting or removing [`crate::scene::InScene`], whose hooks keep the scene's
    /// list. An entity with a parent is skipped, since it is in its parent's scene, and so is one
    /// whose scene has gone, by the rule a parent that has gone is skipped by. See
    /// [`crate::scene`].
    SetScene = 8,
    /// Play a clip on `count` animators.
    ///
    /// The payload is `count` entity ids, then `count` clip ids, then `count` plays, then `count`
    /// layers, then `count` priorities, then `count` actions, all `u64`: a play is the fade in
    /// seconds as an `f32` in its low half and how it loops in its high half - 0 as the clip says,
    /// 1 looping, 2 once; a layer is [`crate::animation::layer_key`] of its name, 0 for the first; a
    /// priority an `i32` in the low half; an action the id the buffer gave the play as it was
    /// recorded, which it is asked about by. An animator that has gone is skipped; one that is not
    /// one yet plays the clip once it is. See [`crate::animation::play_action_as`].
    PlayClip = 9,
    /// Stop what `count` animators play.
    ///
    /// The payload is `count` entity ids, then `count` layers, all `u64`: on an animator a
    /// controller runs, what code played on the layer, 0 for every layer. See
    /// [`crate::animation::stop_layer`].
    StopClips = 10,
    /// Set how much of a layer of `count` animators a controller runs is laid over the others.
    ///
    /// The payload is `count` entity ids, then `count` layers, then `count` weights, all `u64`: a
    /// layer is [`crate::animation::layer_key`] of its name; a weight is the weight as an `f32` in
    /// its low half and the seconds it goes there over as an `f32` in its high half. An animator
    /// that has gone is skipped. See [`crate::animation::set_layer_weight`].
    SetLayerWeight = 11,
    /// Give one entity's list its items, in place of what it held: `archetype` is the list
    /// component, `count` is 1, and the payload is the entity's id, how many items as a `u64`, and
    /// that many items' bytes. An entity that has gone, or that carries no such list, is skipped.
    /// What a spawn of an entity with a list fills it with; see [`crate::list`].
    SetList = 12,
    /// Give one entity a name, or take its name away: `count` is 1, and the payload is the
    /// entity's id, how many bytes the name is as a `u64`, and that many bytes of UTF-8, none for
    /// no name. An entity that has gone is skipped. What a system names an entity with, holding
    /// spans a name given in place would move; see [`AbyssWorld::set_entity_name`].
    SetName = 13,
    /// Start a tween of one entity: `count` is 1, and the payload is the entity's id, then eight
    /// `u32`s - its seconds and its delay as `f32`s, its ease ([`crate::tween::Ease`]), how many
    /// times it goes, its flags (1 ping-pong, 2 by the real clock, 4 its start given), the unit a UI
    /// length goes in ([`crate::model::animation::LengthUnit::ALL`]), how many numbers it goes to and
    /// how many bytes its fields' names are - then the numbers it goes to, as many it starts from
    /// where its flags say, each an `f32`, and the names, UTF-8, one to a line. An entity that has
    /// gone is skipped, and a tween refused is said in the log. See [`crate::tween::start`].
    Tween = 14,
    /// Start a tween of one material's value: laid out as [`Tween`](Self::Tween) is, with the
    /// material's id where the entity's is, the unit unused, and the value's name where the fields'
    /// are. A material that has gone is skipped, and a tween refused is said in the log. See
    /// [`crate::tween::start_material`].
    MaterialTween = 15,
}

impl CommandKind {
    /// Converts the ABI representation.
    pub const fn from_abi(value: u32) -> Option<Self> {
        match value {
            0 => Some(Self::Spawn),
            1 => Some(Self::Despawn),
            2 => Some(Self::AddComponents),
            3 => Some(Self::RemoveComponents),
            4 => Some(Self::SetParent),
            5 => Some(Self::ClearParent),
            6 => Some(Self::SetMesh),
            7 => Some(Self::SetMaterial),
            8 => Some(Self::SetScene),
            9 => Some(Self::PlayClip),
            10 => Some(Self::StopClips),
            11 => Some(Self::SetLayerWeight),
            12 => Some(Self::SetList),
            13 => Some(Self::SetName),
            14 => Some(Self::Tween),
            15 => Some(Self::MaterialTween),
            _ => None,
        }
    }
}

/// One recorded command. Crosses the FFI boundary by value, so the layout is part of the ABI.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct CommandHeader {
    /// [`CommandKind`] as its ABI representation.
    pub kind: u32,
    /// The component set this command creates, adds, or removes; ignored for a despawn.
    pub archetype: u32,
    /// Number of entities this command affects.
    pub count: u32,
    /// Byte offset into the data blob where this command's payload starts.
    pub data_offset: u32,
}

/// A registered set of component types that entities can be created with, given, or stripped of.
///
/// Registered once rather than passed per command so that the component ids are validated at
/// setup instead of mid-frame, and so both sides can cache the layout arithmetic.
#[derive(Debug, Clone)]
pub struct ArchetypeSpec {
    components: Vec<ComponentId>,
    sizes: Vec<usize>,
    aligns: Vec<usize>,
    /// The first component whose values cannot be made from bytes, if any.
    ///
    /// Such an archetype can still take components *away* - removing a light drops it through its
    /// own type - but a spawn or an add would copy bytes into it, and bytes are not a value of it.
    /// Decided once here so the frame's commands pay a comparison rather than a lookup per
    /// component; see [`crate::AbyssWorld::is_made_from_bytes`]. A list is not one: see `lists`.
    not_plain: Option<u32>,
    /// For each component that is a list, how big and how aligned one item is. A spawn or an add
    /// gives a list an empty one, never the bytes a caller sent for it: those would be a header
    /// naming items the caller does not own. An empty one owns nothing, so it can be given to any
    /// number of entities.
    lists: Vec<Option<(u32, u32)>>,
}

impl ArchetypeSpec {
    /// The components an entity of this archetype carries, in declaration order.
    pub fn components(&self) -> &[ComponentId] {
        &self.components
    }

    /// Number of components.
    pub fn len(&self) -> usize {
        self.components.len()
    }

    /// Whether the archetype is the empty set, whose entities carry nothing yet.
    pub fn is_empty(&self) -> bool {
        self.components.is_empty()
    }

    /// An empty list of each component that is a list, and nothing for the rest.
    fn empty_lists(&self) -> Vec<Option<ListHeader>> {
        self.lists
            .iter()
            .map(|list| list.map(|(size, align)| ListHeader::empty(size, align)))
            .collect()
    }

    /// Byte offset of each component's column for a batch of `count` entities, and the total size.
    ///
    /// This is the layout rule both sides of the FFI boundary implement, shared by the two
    /// commands that carry values: spawn and add. The payload starts with the batch's entity ids
    /// as packed `u64`s - for a spawn those are the ids the engine reserved, so a caller knows what
    /// it created before the command is applied; for an add they are the entities to change. The
    /// component columns follow in declaration order, each starting at the next offset satisfying
    /// its own alignment - `OwningPtr` requires an aligned pointer per value, so packing them
    /// tightly would be unsound for anything but byte-aligned data.
    pub fn column_offsets(&self, count: usize) -> (Vec<usize>, usize) {
        let mut offsets = Vec::with_capacity(self.components.len());

        // The entity block comes first and is always at offset zero.
        let mut cursor = count * size_of::<u64>();

        for i in 0..self.components.len() {
            cursor = align_up(cursor, self.aligns[i]);
            offsets.push(cursor);
            cursor += self.sizes[i] * count;
        }

        (offsets, cursor)
    }
}

const fn align_up(value: usize, align: usize) -> usize {
    debug_assert!(align.is_power_of_two());
    (value + align - 1) & !(align - 1)
}

/// Reserves entity ids that a later spawn command will create.
///
/// This is how a caller learns what it created before the frame ends: the ids come back
/// immediately, the entities appear when the buffer is applied. It is the same mechanism Bevy's
/// own `Commands` uses (bevy_ecs 0.20.1, `src/entity/mod.rs:781`).
///
/// # Leaks
///
/// A reserved id that is never spawned at is consumed: upstream is explicit that losing one leaks
/// it, and [`release`] turns out not to recover it either. Reserve only what will be spawned.
pub fn reserve(world: &AbyssWorld, count: u32) -> Vec<u64> {
    world.bevy_world().entity_allocator().alloc_many(count).map(|entity| entity.to_bits()).collect()
}

/// Hands reserved ids back to the allocator.
///
/// Silently ignores malformed ids: this is a cleanup path, and failing it would leave the caller
/// with no way to tidy up after an error.
///
/// # Best-effort, not a guarantee
///
/// Against Bevy 0.20.1 this does *not* make the ids available again: a reserve after a release,
/// even after a flush, takes none of them. It is called as the documented counterpart, which may
/// matter for ids through a spawn/despawn cycle. So **abandoning a recorded spawn consumes entity
/// indices**, of a 32-bit space: a known gap.
pub fn release(world: &mut AbyssWorld, ids: &[u64]) {
    let entities: Vec<Entity> =
        ids.iter().filter_map(|&bits| Entity::try_from_bits(bits)).collect();

    if !entities.is_empty() {
        world.bevy_world_mut().entity_allocator_mut().free_many(&entities);
    }
}

/// The archetypes registered against a world.
#[derive(Debug, Default)]
pub struct ArchetypeRegistry {
    archetypes: Vec<ArchetypeSpec>,
}

impl ArchetypeRegistry {
    /// Creates an empty registry.
    pub fn new() -> Self {
        Self::default()
    }

    /// Number of registered archetypes.
    pub fn len(&self) -> usize {
        self.archetypes.len()
    }

    /// Whether nothing is registered.
    pub fn is_empty(&self) -> bool {
        self.archetypes.is_empty()
    }

    /// Looks up an archetype by id.
    pub fn get(&self, id: u32) -> AbyssResult<&ArchetypeSpec> {
        self.archetypes.get(id as usize).ok_or(AbyssError::ArchetypeNotRegistered(id))
    }

    /// Registers an archetype, returning its id.
    ///
    /// The empty set is one: an entity spawned with it carries nothing yet, which is what a scene's
    /// entity is when everything it carries is Bevy's own and comes afterwards, by its type.
    pub fn register(&mut self, world: &AbyssWorld, components: &[u32]) -> AbyssResult<u32> {
        let mut sizes = Vec::with_capacity(components.len());
        let mut aligns = Vec::with_capacity(components.len());

        for (i, &component) in components.iter().enumerate() {
            world.validate_table_component(component)?;

            if components[..i].contains(&component) {
                return Err(AbyssError::DuplicateQueryTerm(component));
            }

            let layout = world
                .bevy_world()
                .components()
                .get_info(ComponentId::new(component as usize))
                .expect("validated immediately above")
                .layout();

            sizes.push(layout.size());
            aligns.push(layout.align());
        }

        let lists: Vec<Option<(u32, u32)>> = components
            .iter()
            .map(|&c| world.list_item(c).map(|item| (item.size, item.align)))
            .collect();
        let not_plain = components
            .iter()
            .zip(&lists)
            .find(|&(&c, list)| list.is_none() && !world.is_made_from_bytes(c))
            .map(|(&c, _)| c);

        let id = self.archetypes.len() as u32;
        self.archetypes.push(ArchetypeSpec {
            components: components.iter().map(|&c| ComponentId::new(c as usize)).collect(),
            sizes,
            aligns,
            not_plain,
            lists,
        });

        Ok(id)
    }
}

/// Applies a recorded command buffer to the world.
///
/// # Safety
///
/// `data` must be valid for reads of `data_len` bytes, and every command's payload must lie
/// within it and hold values matching its archetype's components.
///
/// # Errors
///
/// A command naming an unknown archetype or reaching outside the data blob is rejected. Every
/// command is validated before any applies, so a malformed buffer changes nothing instead of
/// leaving a frame half applied.
///
/// An entity id is an error only in a spawn, where the engine chose it; elsewhere an id that no
/// longer names a live entity is skipped and counted in the outcome (see the module docs).
pub unsafe fn apply(
    world: &mut AbyssWorld,
    headers: &[CommandHeader],
    data: *const u8,
    data_len: usize,
) -> AbyssResult<CommandOutcome> {
    if headers.is_empty() {
        return Ok(CommandOutcome::default());
    }

    if data.is_null() && data_len > 0 {
        return Err(AbyssError::NullArgument("data"));
    }

    // Pass 1: validate everything. Nothing is applied until the whole buffer is known good.
    for header in headers {
        // SAFETY: forwarded to the caller's obligation on `data`.
        unsafe { check(world, header, data, data_len) }?;
    }

    // Pass 2: apply.
    let mut outcome = CommandOutcome::default();

    for header in headers {
        let kind = CommandKind::from_abi(header.kind).expect("validated in pass 1");
        let count = header.count as usize;

        // Every command's payload opens with `count` packed entity ids. Empty commands are legal
        // and `data` may be null then, which `from_raw_parts` rejects even for a zero-length
        // slice, so they take the borrowed-empty path instead.
        let ids: &[u64] = if count == 0 {
            &[]
        } else {
            // SAFETY: pass 1 proved this command's payload lies inside `data`, which the caller
            // guarantees is readable for `data_len` bytes, and that it opens with `count` ids.
            unsafe {
                core::slice::from_raw_parts(
                    data.add(header.data_offset as usize).cast::<u64>(),
                    count,
                )
            }
        };

        match kind {
            CommandKind::Spawn => {
                // SAFETY: as above, and pass 1 proved the columns follow the ids.
                unsafe { apply_spawn(world, header, data)? };
                outcome.spawned += count as u32;
            }
            CommandKind::SetList => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_list(world, header, data, ids) }?;
            }
            CommandKind::SetName => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_name(world, header, data, ids) }?;
            }
            CommandKind::Tween => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_tween(world, header, data, ids) };
            }
            CommandKind::MaterialTween => {
                // SAFETY: as above.
                outcome.added += unsafe { apply_material_tween(world, header, data, ids) };
            }
            CommandKind::Despawn => {
                outcome.despawned += apply_despawn(world, ids)?;
            }
            CommandKind::AddComponents => {
                // SAFETY: as above, and pass 1 proved the columns follow the ids.
                outcome.added += unsafe { apply_add(world, header, data)? };
            }
            CommandKind::RemoveComponents => {
                outcome.removed += apply_remove_components(world, header, ids)?;
            }
            CommandKind::SetParent => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_parent(world, ids) }?;
            }
            CommandKind::ClearParent => {
                outcome.removed += apply_clear_parent(world, ids)?;
            }
            CommandKind::SetMesh => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_mesh(world, ids) }?;
            }
            CommandKind::PlayClip => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_play_clip(world, ids) }?;
            }
            CommandKind::StopClips => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.removed += unsafe { apply_stop_clips(world, ids) }?;
            }
            CommandKind::SetLayerWeight => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_layer_weight(world, ids) }?;
            }
            CommandKind::SetMaterial => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_material(world, ids) }?;
            }
            CommandKind::SetScene => {
                // SAFETY: pass 1 proved this command's payload lies within `data` as its kind says.
                outcome.added += unsafe { apply_set_scene(world, ids) }?;
            }
        }
    }

    // A structural change of any kind moves entities between tables, so every outstanding chunk
    // pointer has to be treated as stale. Cheaper to stamp once here than per command.
    if outcome != CommandOutcome::default() {
        world.invalidate();
    }

    Ok(outcome)
}

/// Pass 1 of [`apply`] for one command: its kind is known, its payload lies within `data` and is as
/// long as its kind and count say, and a spawn's entity ids are reserved and not spawned yet.
///
/// # Safety
///
/// `data` must be null or valid for reads of `data_len` bytes.
unsafe fn check(
    world: &AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
    data_len: usize,
) -> AbyssResult<()> {
    let kind = CommandKind::from_abi(header.kind).ok_or(AbyssError::UnknownCommand(header.kind))?;
    let offset = header.data_offset as usize;
    let count = header.count as usize;

    let required = match kind {
        CommandKind::Spawn | CommandKind::AddComponents => {
            let archetype = world.archetypes().get(header.archetype)?;

            // Values travel in these two, as bytes, and a component with a Rust type of its
            // own is not made of bytes. Refused here, in the pass that changes nothing, so a
            // buffer that asks for one is rejected whole rather than half applied.
            if let Some(component) = archetype.not_plain {
                return Err(AbyssError::ComponentNotPlainData(component));
            }

            archetype.column_offsets(count).1
        }
        CommandKind::RemoveComponents => {
            // No values travel, but the archetype still has to be real: it is what says which
            // components to take away.
            world.archetypes().get(header.archetype)?;
            count * size_of::<u64>()
        }
        // Child ids then parent ids, so the generic "ids first" slice below still names the
        // entities the command is about.
        CommandKind::SetParent => count * 2 * size_of::<u64>(),
        // Entity ids, then a mesh id and a material id for each.
        CommandKind::SetMesh => count * 3 * size_of::<u64>(),
        // Entity ids, then a material id for each.
        CommandKind::SetMaterial => count * 2 * size_of::<u64>(),
        // Entity ids, then a scene for each.
        CommandKind::SetScene => count * 2 * size_of::<u64>(),
        // Entity ids, then a clip, a play, a layer, a priority and an action for each.
        CommandKind::PlayClip => count * 6 * size_of::<u64>(),
        // Entity ids, then a layer for each.
        CommandKind::StopClips => count * 2 * size_of::<u64>(),
        // Entity ids, then a layer and a weight for each.
        CommandKind::SetLayerWeight => count * 3 * size_of::<u64>(),
        CommandKind::Despawn | CommandKind::ClearParent => count * size_of::<u64>(),
        // The entity and how many bytes, then the bytes, which must be UTF-8.
        CommandKind::SetName => {
            if count != 1 || offset.checked_add(16).is_none_or(|end| end > data_len) {
                return Err(AbyssError::CommandOutOfBounds { offset: header.data_offset });
            }

            // SAFETY: the check above proved the payload holds the entity and the length.
            let length = unsafe { data.add(offset + 8).cast::<u64>().read_unaligned() };
            let required = usize::try_from(length)
                .ok()
                .and_then(|length| length.checked_add(16))
                .filter(|&required| offset.checked_add(required).is_some_and(|end| end <= data_len))
                .ok_or(AbyssError::CommandOutOfBounds { offset: header.data_offset })?;

            // SAFETY: the check above proved the payload holds the name's bytes.
            let bytes =
                unsafe { core::slice::from_raw_parts(data.add(offset + 16), required - 16) };
            core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
            required
        }
        // The entity, or the material, and eight numbers, then what it goes to and from, then the
        // names, UTF-8.
        CommandKind::Tween | CommandKind::MaterialTween => {
            if count != 1 || offset.checked_add(TWEEN_HEAD).is_none_or(|end| end > data_len) {
                return Err(AbyssError::CommandOutOfBounds { offset: header.data_offset });
            }

            // SAFETY: the check above proved the payload holds the entity and the eight numbers.
            let word =
                |at: usize| unsafe { data.add(offset + 8 + at * 4).cast::<u32>().read_unaligned() };
            let (flags, numbers, names) = (word(4), word(6) as usize, word(7) as usize);
            let sets = if flags & 4 != 0 { 2 } else { 1 };
            let required = numbers
                .checked_mul(4 * sets)
                .and_then(|floats| floats.checked_add(TWEEN_HEAD))
                .and_then(|head| head.checked_add(names))
                .filter(|&required| offset.checked_add(required).is_some_and(|end| end <= data_len))
                .ok_or(AbyssError::CommandOutOfBounds { offset: header.data_offset })?;

            // SAFETY: the check above proved the payload holds the names' bytes.
            let bytes =
                unsafe { core::slice::from_raw_parts(data.add(offset + required - names), names) };
            core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
            required
        }
        // The entity and how many items, then the items.
        CommandKind::SetList => {
            let item = world
                .list_item(header.archetype)
                .ok_or(AbyssError::ComponentNotAList(header.archetype))?;
            if count != 1 || offset.checked_add(16).is_none_or(|end| end > data_len) {
                return Err(AbyssError::CommandOutOfBounds { offset: header.data_offset });
            }

            // SAFETY: the check above proved the payload holds the entity and the count.
            let items = unsafe { data.add(offset + 8).cast::<u64>().read_unaligned() };
            usize::try_from(items)
                .ok()
                .and_then(|items| items.checked_mul(item.size as usize))
                .and_then(|bytes| bytes.checked_add(16))
                .ok_or(AbyssError::CommandOutOfBounds { offset: header.data_offset })?
        }
    };

    if offset.checked_add(required).is_none_or(|end| end > data_len) {
        return Err(AbyssError::CommandOutOfBounds { offset: header.data_offset });
    }

    // Spawn ids are checked here rather than while spawning, so that applying is genuinely
    // all-or-nothing. If a bad id were only caught mid-apply, earlier commands would already
    // have run and the caller could not tell which of its reserved ids became live entities
    // and which are still free to release. The other commands name entities the caller did not
    // choose the ids for, so they are tolerant instead - see the module docs.
    // `count > 0` is not redundant: an empty command is legal, and `from_raw_parts` requires a
    // non-null pointer even for a zero-length slice, which `data` is allowed to be here.
    if kind == CommandKind::Spawn && count > 0 {
        // SAFETY: the bounds check above proved the payload holds `count` packed ids.
        let ids = unsafe { core::slice::from_raw_parts(data.add(offset).cast::<u64>(), count) };

        for &packed in ids {
            let Some(entity) = Entity::try_from_bits(packed) else {
                return Err(AbyssError::MalformedEntityId(packed));
            };

            // Not `contains`, which only asks whether the id is *valid* - a reserved id is,
            // which is the whole point of reserving. `get` distinguishes the three cases:
            // spawned already, valid but not yet spawned, or not a real id at all.
            match world.bevy_world().entities().get(entity) {
                Err(_) => return Err(AbyssError::MalformedEntityId(packed)),
                Ok(Some(_)) => return Err(AbyssError::EntityAlreadyExists(packed)),
                Ok(None) => {}
            }
        }
    }

    Ok(())
}

/// Applies [`CommandKind::SetList`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_list(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
    ids: &[u64],
) -> AbyssResult<u32> {
    let mut done = 0;
    let size = world.list_item(header.archetype).map_or(0, |item| item.size as usize);
    // SAFETY: pass 1 proved the payload holds the entity, the count and the items.
    let items = unsafe {
        let base = data.add(header.data_offset as usize);
        let length = base.add(8).cast::<u64>().read_unaligned() as usize * size;
        core::slice::from_raw_parts(base.add(16), length)
    };
    if world.set_list(ids[0], header.archetype, items).is_ok() {
        done += 1;
    }

    Ok(done)
}

/// Applies [`CommandKind::SetName`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_name(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
    ids: &[u64],
) -> AbyssResult<u32> {
    let mut done = 0;
    // SAFETY: pass 1 proved the payload holds the entity, the length and the bytes,
    // and that the bytes are UTF-8.
    let name = unsafe {
        let base = data.add(header.data_offset as usize);
        let length = base.add(8).cast::<u64>().read_unaligned() as usize;
        core::str::from_utf8_unchecked(core::slice::from_raw_parts(base.add(16), length))
    };
    if matches!(world.set_entity_name(ids[0], (!name.is_empty()).then_some(name)), Ok(true)) {
        done += 1;
    }

    Ok(done)
}

/// How many bytes a [`CommandKind::Tween`] opens with: the entity, and eight numbers.
const TWEEN_HEAD: usize = 8 + 8 * 4;

/// Applies [`CommandKind::Tween`] to the entity `ids` names: 1 where it started the tween, 0 where
/// the entity has gone or the tween was refused, which is said in the log.
///
/// # Safety
///
/// Pass 1 proved the payload lies within `data` as the kind says: the head, the numbers and the
/// names, which are UTF-8.
unsafe fn apply_tween(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
    ids: &[u64],
) -> u32 {
    // SAFETY: as the function's safety says.
    let Some(asked) = (unsafe { TweenAsked::read(header, data) }) else {
        return 0;
    };
    let unit = crate::model::animation::LengthUnit::ALL
        .get(asked.unit as usize)
        .copied()
        .unwrap_or_default();
    let fields: Vec<&str> = asked.names.split('\n').collect();
    match world.start_tween(ids[0], &fields, &asked.to, asked.from.as_deref(), unit, asked.timing) {
        Ok(_) => 1,
        Err(AbyssError::EntityNotFound(_) | AbyssError::MalformedEntityId(_)) => 0,
        Err(refused) => {
            bevy_log::warn!("A tween of {} was not started: {refused}", fields.join(", "));
            0
        }
    }
}

/// Applies [`CommandKind::MaterialTween`] to the material `ids` names: 1 where it started the
/// tween, 0 where the material has gone or the tween was refused, which is said in the log.
///
/// # Safety
///
/// As [`apply_tween`].
unsafe fn apply_material_tween(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
    ids: &[u64],
) -> u32 {
    // SAFETY: as the function's safety says.
    let Some(asked) = (unsafe { TweenAsked::read(header, data) }) else {
        return 0;
    };
    match world.start_material_tween(
        ids[0],
        asked.names,
        &asked.to,
        asked.from.as_deref(),
        asked.timing,
    ) {
        Ok(_) => 1,
        Err(AbyssError::AssetNotFound(_) | AbyssError::AssetReleased(_)) => 0,
        Err(refused) => {
            bevy_log::warn!("A tween of a material's {} was not started: {refused}", asked.names);
            0
        }
    }
}

/// What a [`CommandKind::Tween`] or [`CommandKind::MaterialTween`] asks for, read from its payload.
struct TweenAsked<'a> {
    timing: crate::tween::TweenTiming,
    /// The unit a UI length goes in, as [`crate::model::animation::LengthUnit::ALL`] numbers it.
    unit: u32,
    to: Vec<f32>,
    from: Option<Vec<f32>>,
    /// The fields' names, one to a line, or the material's value's.
    names: &'a str,
}

impl TweenAsked<'_> {
    /// Reads the payload; none for an ease no tween knows, which is said in the log.
    ///
    /// # Safety
    ///
    /// As [`apply_tween`].
    unsafe fn read(header: &CommandHeader, data: *const u8) -> Option<Self> {
        // SAFETY: as the function's safety says.
        let base = unsafe { data.add(header.data_offset as usize) };
        // SAFETY: as above; the head holds the eight numbers after the id.
        let word = |at: usize| unsafe { base.add(8 + at * 4).cast::<u32>().read_unaligned() };
        let (flags, numbers, names) = (word(4), word(6) as usize, word(7) as usize);
        let floats = |at: usize| -> Vec<f32> {
            (0..numbers)
                .map(|i| {
                    // SAFETY: as above; `f32`s read unaligned.
                    unsafe { base.add(at + i * 4).cast::<f32>().read_unaligned() }
                })
                .collect()
        };
        let sets = if flags & 4 != 0 { 2 } else { 1 };
        // SAFETY: as above; pass 1 proved the names UTF-8.
        let names = unsafe {
            core::str::from_utf8_unchecked(core::slice::from_raw_parts(
                base.add(TWEEN_HEAD + numbers * 4 * sets),
                names,
            ))
        };
        let Some(ease) = crate::tween::Ease::from_number(word(2)) else {
            bevy_log::warn!("A tween was not started: {} is no ease a tween knows", word(2));
            return None;
        };
        Some(Self {
            timing: crate::tween::TweenTiming {
                seconds: f32::from_bits(word(0)),
                delay: f32::from_bits(word(1)),
                ease,
                loops: word(3),
                ping_pong: flags & 1 != 0,
                unscaled: flags & 2 != 0,
            },
            unit: word(5),
            to: floats(TWEEN_HEAD),
            from: (flags & 4 != 0).then(|| floats(TWEEN_HEAD + numbers * 4)),
            names,
        })
    }
}

/// Applies [`CommandKind::Despawn`] to the entities `ids` names: how many it despawned.
fn apply_despawn(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    for &packed in ids {
        // A skipped id is not an error: the buffer may legitimately name an entity
        // that a previous command in the same frame already removed - and not a warning
        // either, which is why `AbyssWorld::despawn` does not pass on the one Bevy's
        // own would write into the log.
        if let Some(entity) = Entity::try_from_bits(packed)
            && world.despawn(entity)
        {
            done += 1;
        }
    }

    Ok(done)
}

/// Applies [`CommandKind::RemoveComponents`] to the entities `ids` names: how many it reached.
fn apply_remove_components(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    ids: &[u64],
) -> AbyssResult<u32> {
    let mut done = 0;
    let components = world.archetypes().get(header.archetype)?.components().to_vec();

    for &packed in ids {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };

        let Ok(mut target) = world.bevy_world_mut().get_entity_mut(entity) else {
            continue;
        };

        // Cannot panic: `remove_by_ids` panics only on a `ComponentId` the world does
        // not know or an entity despawned underneath it (bevy_ecs 0.20.1,
        // `src/world/entity_access/world_mut.rs:1555`). The ids were validated when the
        // archetype was registered against this world, and the fetch above proved the
        // entity is live. Components the entity does not have are skipped rather than
        // rejected - Bevy builds the remover with `require_all: false`.
        target.remove_by_ids(&components);
        done += 1;
    }

    Ok(done)
}

/// Applies [`CommandKind::SetParent`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_parent(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    // The parent block follows the child block, both `count` long.
    // SAFETY: pass 1 proved the payload holds `count * 2` packed ids.
    let parents = unsafe { following(ids, 1) };

    for (&child, &parent) in ids.iter().zip(parents) {
        let (Some(child), Some(parent)) =
            (Entity::try_from_bits(child), Entity::try_from_bits(parent))
        else {
            continue;
        };

        // A parent that is not alive would leave `Children` pointing at nothing, so
        // the pair is skipped rather than half-applied. Same rule as everywhere else:
        // the caller did not choose when these entities died.
        if !world.bevy_world().entities().contains(parent) {
            continue;
        }

        if let Ok(mut entity) = world.bevy_world_mut().get_entity_mut(child) {
            entity.insert(ChildOf(parent));
            done += 1;
        }
    }

    Ok(done)
}

/// Applies [`CommandKind::ClearParent`] to the entities `ids` names: how many it reached.
fn apply_clear_parent(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    for &packed in ids {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };

        if let Ok(mut entity) = world.bevy_world_mut().get_entity_mut(entity) {
            // Removing a `ChildOf` an entity does not have is a no-op upstream, so an
            // already-detached entity needs no special case.
            entity.remove::<ChildOf>();
            done += 1;
        }
    }

    Ok(done)
}

/// Applies [`CommandKind::SetMesh`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_mesh(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let count = ids.len();
    let mut done = 0;
    // The mesh ids and then the material ids follow the entity block, `count` each.
    // SAFETY: pass 1 proved the payload holds `count` ids and `2 * count` more.
    let assets: &[u64] = unsafe { following(ids, 2) };

    let mut entities = Vec::with_capacity(count);
    let mut meshes = Vec::with_capacity(count);
    let mut materials = Vec::with_capacity(count);
    for (i, &packed) in ids.iter().enumerate() {
        if let Some(entity) = Entity::try_from_bits(packed) {
            entities.push(entity);
            meshes.push(assets[i]);
            materials.push(assets[count + i]);
        }
    }

    done += world.with_registry(|bevy, registry| {
        crate::asset::attach_meshes(bevy, registry, &entities, &meshes, &materials)
    })?;

    Ok(done)
}

/// Applies [`CommandKind::PlayClip`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_play_clip(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let count = ids.len();
    let mut done = 0;
    // The clip ids, the plays, the layers, the priorities and the actions follow the entity
    // block, `count` each.
    // SAFETY: pass 1 proved the payload holds `count` ids and `5 * count` more.
    let rest: &[u64] = unsafe { following(ids, 5) };

    for (i, &packed) in ids.iter().enumerate() {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };
        if world.bevy_world().get_entity(entity).is_err() {
            continue;
        }

        // An unknown clip or a fade that is no time is the caller's mistake, as an
        // unknown mesh is: an error, which pass 1 could not have caught.
        let (clip, play) = (rest[i], rest[count + i]);
        let looped = match play >> 32 {
            1 => Some(true),
            2 => Some(false),
            _ => None,
        };
        let (layer, priority) = (rest[2 * count + i], rest[3 * count + i] as i32);
        let fade = f32::from_bits(play as u32);
        world.play_action_as(packed, rest[4 * count + i], clip, fade, looped, layer, priority)?;
        done += 1;
    }

    Ok(done)
}

/// Applies [`CommandKind::StopClips`] to the entities `ids` names: how many it reached.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_stop_clips(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    // A layer for each follows the entity block.
    // SAFETY: pass 1 proved the payload holds `count` ids and `count` more.
    let layers: &[u64] = unsafe { following(ids, 1) };
    for (&packed, &layer) in ids.iter().zip(layers) {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };
        if world.bevy_world().get_entity(entity).is_ok() {
            world.stop_layer(packed, layer)?;
            done += 1;
        }
    }

    Ok(done)
}

/// Applies [`CommandKind::SetLayerWeight`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_layer_weight(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let count = ids.len();
    let mut done = 0;
    // The layers and then the weights follow the entity block, `count` each.
    // SAFETY: pass 1 proved the payload holds `count` ids and `2 * count` more.
    let rest: &[u64] = unsafe { following(ids, 2) };
    for (i, &packed) in ids.iter().enumerate() {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };
        if world.bevy_world().get_entity(entity).is_err() {
            continue;
        }
        let (layer, weight) = (rest[i], rest[count + i]);
        let (fade, weight) = (f32::from_bits((weight >> 32) as u32), f32::from_bits(weight as u32));
        world.set_layer_weight(packed, layer, weight, fade)?;
        done += 1;
    }

    Ok(done)
}

/// Applies [`CommandKind::SetMaterial`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_material(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    // A material id for each entity follows the entity block.
    // SAFETY: pass 1 proved the payload holds `count` ids and `count` more.
    let assets: &[u64] = unsafe { following(ids, 1) };

    done += world.with_registry(|bevy, registry| {
        let mut attached = 0;
        for (i, &packed) in ids.iter().enumerate() {
            let Some(entity) = Entity::try_from_bits(packed) else {
                continue;
            };

            // An unknown asset id is the caller's mistake rather than a dead entity, so
            // unlike a missing entity it is an error. Pass 1 could not have caught it:
            // it validates shapes, and this needs the registry.
            if crate::asset::attach_material(bevy, registry, entity, assets[i])? {
                attached += 1;
            }
        }

        Ok(attached)
    })?;

    Ok(done)
}

/// Applies [`CommandKind::SetScene`] to the entities `ids` names: how many it changed.
///
/// # Safety
///
/// Pass 1 of [`apply`] has proved the command's payload holds what its kind says, its entity ids
/// first, which `ids` is.
unsafe fn apply_set_scene(world: &mut AbyssWorld, ids: &[u64]) -> AbyssResult<u32> {
    let mut done = 0;
    // The scene block follows the entity block, both `count` long.
    // SAFETY: pass 1 proved the payload holds `count * 2` packed ids.
    let scenes = unsafe { following(ids, 1) };

    for (&packed, &scene) in ids.iter().zip(scenes) {
        let Some(entity) = Entity::try_from_bits(packed) else {
            continue;
        };

        let into = match scene {
            0 => None,
            bits => match Entity::try_from_bits(bits) {
                Some(scene) => Some(scene),
                None => continue,
            },
        };

        // Gone, under a parent, or bound for a scene that is not there: skipped, as a
        // parent that has gone is, since none of it is something the caller chose
        // when it recorded the command.
        if crate::scene::move_to(world.bevy_world_mut(), entity, into).is_ok() {
            done += 1;
        }
    }

    Ok(done)
}

/// The `blocks` blocks of `ids.len()` values each that follow the entity ids in a command's
/// payload.
///
/// # Safety
///
/// `ids` must be the entity ids opening a payload that pass 1 of [`apply`] proved holds that many
/// blocks after them.
unsafe fn following(ids: &[u64], blocks: usize) -> &[u64] {
    // SAFETY: as the caller promises, the blocks lie in the same payload, straight after the ids.
    unsafe { core::slice::from_raw_parts(ids.as_ptr().add(ids.len()), ids.len() * blocks) }
}

/// # Safety
///
/// `header`'s payload must lie within the buffer `data` points into, and hold values matching the
/// archetype's components.
unsafe fn apply_spawn(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
) -> AbyssResult<()> {
    let count = header.count as usize;
    if count == 0 {
        return Ok(());
    }

    let archetype = world.archetypes().get(header.archetype)?.clone();
    let (offsets, _) = archetype.column_offsets(count);
    let base = header.data_offset as usize;
    let empties = archetype.empty_lists();

    // The ids were handed to the caller when the command was recorded, so the entities have to be
    // created *at* them rather than wherever the allocator would next put one. Anything else would
    // make the id the caller was given refer to a different entity, or to none.
    // SAFETY: pass 1 proved the payload holds `count` packed ids at its start.
    let reserved = unsafe { core::slice::from_raw_parts(data.add(base).cast::<u64>(), count) };

    for (row, &packed) in reserved.iter().enumerate() {
        // Both of these were proved in pass 1; the checks remain so a future change to the
        // validation cannot turn this into undefined behavior silently.
        let Some(id) = Entity::try_from_bits(packed) else {
            return Err(AbyssError::MalformedEntityId(packed));
        };

        let mut entity = world
            .bevy_world_mut()
            .spawn_empty_at(id)
            .map_err(|_| AbyssError::EntityAlreadyExists(packed))?;

        // SAFETY: `insert_by_ids` requires each pointer to reference a valid, owned value of the
        // component at the same index (bevy_ecs 0.20.1,
        // `src/world/entity_access/world_mut.rs:1204`). The caller's payload holds exactly such
        // values, laid out by the rule in `column_offsets`, so each pointer is aligned and
        // in-bounds; a list's is the archetype's empty one, which owns nothing. Bevy copies out of
        // them; the caller's buffer is not read again afterwards.
        unsafe {
            entity.insert_by_ids(
                archetype.components(),
                (0..archetype.len()).map(|column| {
                    value_at(&archetype, &empties, data, base, &offsets, row, column)
                }),
            );
        }
    }

    // No `invalidate` here: `apply` stamps once after the whole buffer, so a frame that records
    // fifty commands costs one version bump rather than fifty.
    Ok(())
}

/// Gives existing entities the archetype's components, returning how many were reached.
///
/// # Safety
///
/// `header`'s payload must lie within the buffer `data` points into, opening with `count` packed
/// entity ids and followed by values matching the archetype's components.
unsafe fn apply_add(
    world: &mut AbyssWorld,
    header: &CommandHeader,
    data: *const u8,
) -> AbyssResult<u32> {
    let count = header.count as usize;
    if count == 0 {
        return Ok(0);
    }

    let archetype = world.archetypes().get(header.archetype)?.clone();
    let (offsets, _) = archetype.column_offsets(count);
    let base = header.data_offset as usize;
    let empties = archetype.empty_lists();

    // SAFETY: pass 1 proved the payload holds `count` packed ids at its start.
    let targets = unsafe { core::slice::from_raw_parts(data.add(base).cast::<u64>(), count) };
    let mut reached = 0;

    for (row, &packed) in targets.iter().enumerate() {
        let Some(id) = Entity::try_from_bits(packed) else {
            continue;
        };

        // A dead target is skipped, not rejected: another system may have destroyed it earlier in
        // this same buffer, which is ordinary gameplay rather than a bug to fail the frame over.
        let Ok(mut target) = world.bevy_world_mut().get_entity_mut(id) else {
            continue;
        };

        // A list the entity already carries keeps its items, as Add Component leaves one: what a
        // caller sends for it is nothing, an empty list.
        let columns: Vec<usize> = (0..archetype.len())
            .filter(|&column| {
                archetype.lists[column].is_none()
                    || !target.contains_id(archetype.components()[column])
            })
            .collect();
        let components: Vec<ComponentId> =
            columns.iter().map(|&column| archetype.components()[column]).collect();

        // SAFETY: `insert_by_ids` requires each pointer to reference a valid, owned value of the
        // component at the same index (bevy_ecs 0.20.1,
        // `src/world/entity_access/world_mut.rs:1204`). The caller's payload holds exactly such
        // values, laid out by the rule in `column_offsets`, so each pointer is aligned and
        // in-bounds; a list's is the archetype's empty one. A component the entity already has is
        // overwritten, which upstream documents; a plain one owns nothing, so nothing leaks, and a
        // list it has is not among them.
        unsafe {
            target.insert_by_ids(
                &components,
                columns.iter().map(|&column| {
                    value_at(&archetype, &empties, data, base, &offsets, row, column)
                }),
            );
        }

        reached += 1;
    }

    Ok(reached)
}

/// The value a spawn or an add gives one component of one row: the caller's bytes, or for a list
/// the archetype's empty one.
///
/// # Safety
///
/// As for `apply_spawn`: the row's values lie inside the buffer `data` points into.
unsafe fn value_at<'a>(
    archetype: &ArchetypeSpec,
    empties: &'a [Option<ListHeader>],
    data: *const u8,
    base: usize,
    offsets: &[usize],
    row: usize,
    column: usize,
) -> OwningPtr<'a> {
    if let Some(empty) = &empties[column] {
        // SAFETY: an empty header is copied out of, never dropped through this pointer, and owns
        // nothing a copy would share.
        return unsafe { OwningPtr::new(NonNull::from(empty).cast()) };
    }

    let byte = base + offsets[column] + row * archetype.sizes[column];
    // SAFETY: the caller's buffer holds the row's values, laid out by `column_offsets`.
    unsafe { OwningPtr::new(NonNull::new_unchecked(data.add(byte).cast_mut())) }
}

/// What applying a buffer did.
///
/// Every count is of entities the command actually *reached*: ids that no longer named a live
/// entity are skipped and not counted, so a caller can tell how much of what it asked for
/// happened without the engine having to fail the frame over an entity something else destroyed.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct CommandOutcome {
    /// Entities created.
    pub spawned: u32,
    /// Entities removed. Despawning an already-dead entity is ignored rather than an error,
    /// because two systems independently deciding to remove the same thing is ordinary gameplay.
    pub despawned: u32,
    /// Live entities an add reached, plus parents successfully set. Both insert a component -
    /// setting a parent inserts Bevy's `ChildOf` - so they are counted the same way.
    pub added: u32,
    /// Live entities a remove or a parent-clear reached. Counts the entity, not the components
    /// taken from it: one that carried none of them is still reached, it simply had nothing to
    /// lose.
    pub removed: u32,
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::chunk::{Query, QueryTerm};
    use crate::component::ComponentSpec;

    #[repr(C)]
    #[derive(Debug, Clone, Copy, PartialEq)]
    struct Vec3 {
        x: f32,
        y: f32,
        z: f32,
    }

    struct Fixture {
        world: AbyssWorld,
        position: u32,
        velocity: u32,
        archetype: u32,
    }

    fn fixture() -> Fixture {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();
        let velocity = world.register_component(&ComponentSpec::new("Velocity", 12, 4)).unwrap();
        let archetype = world.register_archetype(&[position, velocity]).unwrap();
        Fixture { world, position, velocity, archetype }
    }

    /// Builds a spawn payload: reserved ids first, then the column-major component values.
    fn payload(world: &AbyssWorld, spec: &ArchetypeSpec, values: &[(Vec3, Vec3)]) -> Vec<u8> {
        let ids = reserve(world, values.len() as u32);
        let (offsets, total) = spec.column_offsets(values.len());
        let mut data = ids_payload(&ids, total);

        for (row, (position, velocity)) in values.iter().enumerate() {
            let p = offsets[0] + row * size_of::<Vec3>();
            let v = offsets[1] + row * size_of::<Vec3>();
            data[p..p + size_of::<Vec3>()].copy_from_slice(&position_bytes(*position));
            data[v..v + size_of::<Vec3>()].copy_from_slice(&position_bytes(*velocity));
        }

        data
    }

    /// A payload of nothing but entity ids, padded out to `total` bytes.
    fn ids_payload(ids: &[u64], total: usize) -> Vec<u8> {
        let mut data = vec![0u8; total.max(size_of_val(ids))];

        for (i, id) in ids.iter().enumerate() {
            let at = i * size_of::<u64>();
            data[at..at + size_of::<u64>()].copy_from_slice(&id.to_ne_bytes());
        }

        data
    }

    /// Builds an add payload for a one-component archetype: the targets, then their new values.
    fn one_column_payload(spec: &ArchetypeSpec, ids: &[u64], values: &[Vec3]) -> Vec<u8> {
        let (offsets, total) = spec.column_offsets(ids.len());
        let mut data = ids_payload(ids, total);

        for (row, value) in values.iter().enumerate() {
            let at = offsets[0] + row * size_of::<Vec3>();
            data[at..at + size_of::<Vec3>()].copy_from_slice(&position_bytes(*value));
        }

        data
    }

    /// Reads one component's column out of a resolved single-chunk query.
    fn column<T: Copy>(query: &Query, world: &AbyssWorld, term: usize) -> Vec<T> {
        let chunks = query.chunks(world).unwrap();
        assert_eq!(chunks.len(), 1, "the fixture keeps matching entities in one table");
        let chunk = chunks[0];

        // SAFETY: the caller asks for a term the query selects, and the chunk reports its rows.
        unsafe {
            core::slice::from_raw_parts(
                (*chunk.columns.add(term)).cast::<T>(),
                chunk.count as usize,
            )
        }
        .to_vec()
    }

    fn position_bytes(value: Vec3) -> [u8; 12] {
        let mut bytes = [0u8; 12];
        bytes[0..4].copy_from_slice(&value.x.to_ne_bytes());
        bytes[4..8].copy_from_slice(&value.y.to_ne_bytes());
        bytes[8..12].copy_from_slice(&value.z.to_ne_bytes());
        bytes
    }

    #[test]
    fn spawning_creates_entities_with_the_recorded_values() {
        let mut f = fixture();
        let spec = f.world.archetypes().get(f.archetype).unwrap().clone();

        let values = [
            (Vec3 { x: 1.0, y: 2.0, z: 3.0 }, Vec3 { x: 4.0, y: 5.0, z: 6.0 }),
            (Vec3 { x: 7.0, y: 8.0, z: 9.0 }, Vec3 { x: 10.0, y: 11.0, z: 12.0 }),
        ];
        let data = payload(&f.world, &spec, &values);

        let headers = [CommandHeader { kind: 0, archetype: f.archetype, count: 2, data_offset: 0 }];

        // SAFETY: `data` is a live buffer holding exactly the payload the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.spawned, 2);
        assert_eq!(f.world.entity_count(), 2);

        let mut query =
            Query::new(&f.world, &[QueryTerm::read(f.position), QueryTerm::read(f.velocity)], &[])
                .unwrap();
        query.resolve(&mut f.world).unwrap();
        let chunk = query.chunks(&f.world).unwrap()[0];

        // SAFETY: both columns hold `Vec3`s and the chunk reports two rows.
        let (positions, velocities) = unsafe {
            (
                core::slice::from_raw_parts((*chunk.columns).cast::<Vec3>(), 2),
                core::slice::from_raw_parts((*chunk.columns.add(1)).cast::<Vec3>(), 2),
            )
        };

        assert_eq!(positions[0], values[0].0);
        assert_eq!(velocities[0], values[0].1);
        assert_eq!(positions[1], values[1].0);
        assert_eq!(velocities[1], values[1].1);
    }

    #[test]
    fn despawning_removes_entities_and_tolerates_duplicates() {
        let mut f = fixture();
        let spawned = f.world.spawn_batch(&[f.position, f.velocity], 3).unwrap();

        let mut data = Vec::new();
        // The same entity twice: two systems independently deciding to remove one thing is
        // ordinary gameplay, not an error.
        for entity in [spawned[0], spawned[0], spawned[2]] {
            data.extend_from_slice(&entity.to_bits().to_ne_bytes());
        }

        let headers = [CommandHeader { kind: 1, archetype: 0, count: 3, data_offset: 0 }];

        // SAFETY: `data` holds three packed entity ids, as the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.despawned, 2, "the repeat must not be counted twice");
        assert_eq!(f.world.entity_count(), 1);
    }

    #[test]
    fn spawning_invalidates_outstanding_pointers() {
        let mut f = fixture();
        f.world.spawn_batch(&[f.position, f.velocity], 1).unwrap();

        let spec = f.world.archetypes().get(f.archetype).unwrap().clone();
        let data = payload(
            &f.world,
            &spec,
            &[(Vec3 { x: 0.0, y: 0.0, z: 0.0 }, Vec3 { x: 0.0, y: 0.0, z: 0.0 })],
        );
        let headers = [CommandHeader { kind: 0, archetype: f.archetype, count: 1, data_offset: 0 }];

        let before = f.world.version();
        // SAFETY: as above.
        unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_ne!(f.world.version(), before, "spawning changes the world's shape");
    }

    /// A malformed buffer must change nothing. A partially applied frame would leave the world in
    /// a state no caller asked for and none could reason about.
    #[test]
    fn a_bad_command_rejects_the_whole_buffer() {
        let mut f = fixture();
        let spec = f.world.archetypes().get(f.archetype).unwrap().clone();
        let data = payload(
            &f.world,
            &spec,
            &[(Vec3 { x: 1.0, y: 1.0, z: 1.0 }, Vec3 { x: 1.0, y: 1.0, z: 1.0 })],
        );

        let headers = [
            CommandHeader { kind: 0, archetype: f.archetype, count: 1, data_offset: 0 },
            // Reaches past the end of the blob.
            CommandHeader { kind: 0, archetype: f.archetype, count: 64, data_offset: 0 },
        ];

        // SAFETY: the first command is well formed; the second is rejected before anything runs.
        let error =
            unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap_err();

        assert!(matches!(error, AbyssError::CommandOutOfBounds { .. }));
        assert_eq!(f.world.entity_count(), 0, "the valid command must not have been applied");
    }

    #[test]
    fn unknown_archetypes_and_commands_are_rejected() {
        let mut f = fixture();
        let data = [0u8; 64];

        let unknown_archetype =
            [CommandHeader { kind: 0, archetype: 99, count: 1, data_offset: 0 }];
        // SAFETY: the buffer is live; the command is rejected during validation, before any of
        // it is dereferenced.
        let result = unsafe { apply(&mut f.world, &unknown_archetype, data.as_ptr(), data.len()) };
        assert!(matches!(result, Err(AbyssError::ArchetypeNotRegistered(99)),));

        let unknown_kind = [CommandHeader { kind: 16, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: as above.
        let result = unsafe { apply(&mut f.world, &unknown_kind, data.as_ptr(), data.len()) };
        assert!(matches!(result, Err(AbyssError::UnknownCommand(16)),));
    }

    #[test]
    fn column_offsets_respect_alignment() {
        let mut world = AbyssWorld::new();
        let small = world.register_component(&ComponentSpec::new("Flag", 1, 1)).unwrap();
        let wide = world.register_component(&ComponentSpec::new("Wide", 16, 8)).unwrap();
        let archetype = world.register_archetype(&[small, wide]).unwrap();

        let spec = world.archetypes().get(archetype).unwrap();
        let (offsets, total) = spec.column_offsets(3);

        // Three reserved ids come first, so the columns start after them.
        let entity_block = 3 * size_of::<u64>();
        assert_eq!(offsets[0], entity_block);

        assert_eq!(offsets[1] % 8, 0, "a wide column must start aligned, not packed");
        assert!(offsets[1] >= offsets[0] + 3, "the one-byte column occupies three bytes");
        assert_eq!(total, offsets[1] + 48);
    }

    #[test]
    fn registration_rejects_duplicate_archetypes_and_takes_the_empty_one() {
        let mut f = fixture();

        let empty = f.world.register_archetype(&[]).unwrap();
        let ids = reserve(&f.world, 2);
        let data = ids_payload(&ids, 0);
        let headers = [CommandHeader { kind: 0, archetype: empty, count: 2, data_offset: 0 }];
        // SAFETY: the payload holds two reserved ids and no columns.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();
        assert_eq!(outcome.spawned, 2);
        for id in ids {
            let entity = f.world.bevy_world().entity(Entity::from_bits(id));
            assert_eq!(entity.archetype().component_count(), 0, "carrying nothing yet");
        }

        assert!(matches!(
            f.world.register_archetype(&[f.position, f.position]),
            Err(AbyssError::DuplicateQueryTerm(_)),
        ));
    }

    #[test]
    fn an_empty_buffer_is_a_no_op() {
        let mut f = fixture();
        // SAFETY: there are no commands to read, so the null data pointer is never dereferenced.
        let outcome = unsafe { apply(&mut f.world, &[], core::ptr::null(), 0) }.unwrap();
        assert_eq!(outcome, CommandOutcome::default());
    }

    /// The point of reserving: the caller knows what it created before the command is applied.
    #[test]
    fn reserved_ids_become_the_spawned_entities() {
        let mut f = fixture();
        let spec = f.world.archetypes().get(f.archetype).unwrap().clone();

        let reserved = reserve(&f.world, 2);
        assert_eq!(reserved.len(), 2);
        assert_ne!(reserved[0], reserved[1], "reserved ids must be distinct");

        let (_, total) = spec.column_offsets(2);
        let mut data = vec![0u8; total];
        for (i, id) in reserved.iter().enumerate() {
            let at = i * size_of::<u64>();
            data[at..at + size_of::<u64>()].copy_from_slice(&id.to_ne_bytes());
        }

        let headers = [CommandHeader { kind: 0, archetype: f.archetype, count: 2, data_offset: 0 }];
        // SAFETY: the payload holds the two reserved ids followed by zeroed columns.
        unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        // The entities that now exist are exactly the ones whose ids were handed out.
        let mut query = Query::new(&f.world, &[QueryTerm::read(f.position)], &[]).unwrap();
        query.resolve(&mut f.world).unwrap();
        let chunk = query.chunks(&f.world).unwrap()[0];

        // SAFETY: the chunk reports two rows of entity ids.
        let live = unsafe { core::slice::from_raw_parts(chunk.entities, 2) };
        assert!(reserved.iter().all(|id| live.contains(id)));
    }

    /// Reserving and releasing repeatedly must keep producing usable ids.
    ///
    /// Note what this does *not* assert. Releasing was expected to return ids to the allocator,
    /// but measurement showed it does not: a reserve after a release lands on the same index as
    /// one after no release. So the guarantee here is only that the cycle stays well-behaved -
    /// valid, unique ids every round - and the fact that abandoning a spawn consumes indices is
    /// recorded as a known gap instead of asserted away.
    #[test]
    fn reserve_and_release_cycles_keep_producing_usable_ids() {
        let mut f = fixture();
        let mut seen = std::collections::HashSet::new();

        for round in 0..20 {
            let batch = reserve(&f.world, 64);
            assert_eq!(batch.len(), 64, "round {round} handed out the wrong number of ids");

            for &packed in &batch {
                let entity = Entity::try_from_bits(packed)
                    .unwrap_or_else(|| panic!("round {round} produced a malformed id {packed:#x}"));
                assert_ne!(entity, Entity::PLACEHOLDER, "round {round} gave the placeholder id");
                assert!(seen.insert(packed), "round {round} reissued a live id");
            }

            release(&mut f.world, &batch);
            seen.clear();
        }
    }

    /// The point of add: an entity can gain a component it was not created with, so what a thing
    /// *is* can change during play - picking up a status effect, becoming a target.
    #[test]
    fn adding_gives_an_entity_a_component_it_did_not_have() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position], 2).unwrap();

        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();
        let spec = f.world.archetypes().get(just_velocity).unwrap().clone();

        let ids: Vec<u64> = existing.iter().map(|e| e.to_bits()).collect();
        let values = [Vec3 { x: 1.0, y: 2.0, z: 3.0 }, Vec3 { x: 4.0, y: 5.0, z: 6.0 }];
        let data = one_column_payload(&spec, &ids, &values);

        let headers =
            [CommandHeader { kind: 2, archetype: just_velocity, count: 2, data_offset: 0 }];
        // SAFETY: `data` is a live buffer holding exactly the payload the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.added, 2);
        assert_eq!(f.world.entity_count(), 2, "adding must not create anything");

        // The entities now match a query they could not have matched before.
        let mut query =
            Query::new(&f.world, &[QueryTerm::read(f.position), QueryTerm::read(f.velocity)], &[])
                .unwrap();
        query.resolve(&mut f.world).unwrap();

        let velocities: Vec<Vec3> = column(&query, &f.world, 1);
        assert_eq!(velocities.len(), 2);
        assert!(values.iter().all(|v| velocities.contains(v)));
    }

    /// Adding a component the entity already carries overwrites it. Gameplay wants to say "make
    /// sure this thing is stunned for two seconds" without first asking whether it already is.
    #[test]
    fn adding_a_component_the_entity_already_has_overwrites_it() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position, f.velocity], 1).unwrap();

        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();
        let spec = f.world.archetypes().get(just_velocity).unwrap().clone();

        let replacement = Vec3 { x: 9.0, y: 9.0, z: 9.0 };
        let data = one_column_payload(&spec, &[existing[0].to_bits()], &[replacement]);

        let headers =
            [CommandHeader { kind: 2, archetype: just_velocity, count: 1, data_offset: 0 }];
        // SAFETY: as above.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();
        assert_eq!(outcome.added, 1);

        let mut query = Query::new(&f.world, &[QueryTerm::read(f.velocity)], &[]).unwrap();
        query.resolve(&mut f.world).unwrap();

        assert_eq!(column::<Vec3>(&query, &f.world, 0), vec![replacement]);
    }

    #[test]
    fn removing_takes_a_component_away_and_leaves_the_rest() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position, f.velocity], 3).unwrap();
        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();

        let ids: Vec<u64> = existing[..2].iter().map(|e| e.to_bits()).collect();
        let data = ids_payload(&ids, 0);

        let headers =
            [CommandHeader { kind: 3, archetype: just_velocity, count: 2, data_offset: 0 }];
        // SAFETY: `data` holds two packed entity ids, as the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.removed, 2);
        assert_eq!(f.world.entity_count(), 3, "removing a component must not remove the entity");

        // One entity still has Velocity; all three still have Position.
        let mut with_velocity = Query::new(&f.world, &[QueryTerm::read(f.velocity)], &[]).unwrap();
        with_velocity.resolve(&mut f.world).unwrap();
        assert_eq!(column::<Vec3>(&with_velocity, &f.world, 0).len(), 1);

        let mut with_position = Query::new(&f.world, &[QueryTerm::read(f.position)], &[]).unwrap();
        with_position.resolve(&mut f.world).unwrap();
        let rows: u32 =
            with_position.chunks(&f.world).unwrap().iter().map(|chunk| chunk.count).sum();
        assert_eq!(rows, 3);
    }

    /// Removing a component an entity never had is not an error. Two systems independently
    /// deciding a thing should stop being stunned is ordinary gameplay, not a bug to report.
    #[test]
    fn removing_a_component_the_entity_lacks_is_tolerated() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position], 1).unwrap();
        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();

        let data = ids_payload(&[existing[0].to_bits()], 0);
        let headers =
            [CommandHeader { kind: 3, archetype: just_velocity, count: 1, data_offset: 0 }];

        // SAFETY: `data` holds one packed entity id, as the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.removed, 1, "the entity was reached; it simply had nothing to lose");
        assert_eq!(f.world.entity_count(), 1);
    }

    /// A target that died earlier in the same buffer is skipped, not rejected.
    ///
    /// This is the case the strict/tolerant split exists for: the caller did not choose these ids
    /// and cannot know whether another system destroyed the entity first, so failing the whole
    /// frame over it would punish correct code.
    #[test]
    fn edits_to_entities_that_died_this_frame_are_skipped() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position], 2).unwrap();

        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();
        let spec = f.world.archetypes().get(just_velocity).unwrap().clone();

        // One blob: the despawn's ids, then the add's payload for both entities.
        let ids: Vec<u64> = existing.iter().map(|e| e.to_bits()).collect();
        let mut data = ids_payload(&ids[..1], 0);
        let add_at = data.len();
        data.extend_from_slice(&one_column_payload(
            &spec,
            &ids,
            &[Vec3 { x: 1.0, y: 1.0, z: 1.0 }, Vec3 { x: 2.0, y: 2.0, z: 2.0 }],
        ));

        let headers = [
            CommandHeader { kind: 1, archetype: 0, count: 1, data_offset: 0 },
            CommandHeader {
                kind: 2,
                archetype: just_velocity,
                count: 2,
                data_offset: add_at as u32,
            },
        ];

        // SAFETY: both payloads lie inside `data` at the offsets the headers give.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.despawned, 1);
        assert_eq!(outcome.added, 1, "the survivor was reached; the dead entity was skipped");
        assert_eq!(f.world.entity_count(), 1);
    }

    #[test]
    fn adding_and_removing_invalidate_outstanding_pointers() {
        let mut f = fixture();
        let existing = f.world.spawn_batch(&[f.position, f.velocity], 1).unwrap();
        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();

        let data = ids_payload(&[existing[0].to_bits()], 0);
        let headers =
            [CommandHeader { kind: 3, archetype: just_velocity, count: 1, data_offset: 0 }];

        let before = f.world.version();
        // SAFETY: `data` holds one packed entity id, as the header describes.
        unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_ne!(f.world.version(), before, "the entity moved table");
    }

    /// A buffer that reached nothing must not churn the version stamp, or every idle frame would
    /// force every query in the game to re-resolve.
    #[test]
    fn a_buffer_that_changes_nothing_leaves_the_version_alone() {
        let mut f = fixture();
        let just_velocity = f.world.register_archetype(&[f.velocity]).unwrap();

        // An id that is well formed but names nothing.
        let data = ids_payload(&[Entity::from_raw_u32(4242).unwrap().to_bits()], 0);
        let headers = [
            CommandHeader { kind: 1, archetype: 0, count: 1, data_offset: 0 },
            CommandHeader { kind: 3, archetype: just_velocity, count: 1, data_offset: 0 },
        ];

        let before = f.world.version();
        // SAFETY: `data` holds one packed entity id, which both headers describe.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome, CommandOutcome::default());
        assert_eq!(f.world.version(), before);
    }

    /// Parenting goes through Bevy's `ChildOf`, so the parent's `Children` is maintained for us.
    /// Keeping our own copy of the tree would be a second source of truth about the same thing.
    #[test]
    fn setting_a_parent_populates_the_parents_children() {
        use bevy_ecs::hierarchy::Children;

        let mut f = fixture();
        let entities = f.world.spawn_batch(&[f.position], 3).unwrap();
        let (parent, children) = (entities[0], &entities[1..]);

        let mut data = ids_payload(&children.iter().map(|e| e.to_bits()).collect::<Vec<_>>(), 0);
        for _ in children {
            data.extend_from_slice(&parent.to_bits().to_ne_bytes());
        }

        let headers = [CommandHeader { kind: 4, archetype: 0, count: 2, data_offset: 0 }];
        // SAFETY: the payload holds two child ids followed by two parent ids.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.added, 2);
        assert_eq!(f.world.entity_count(), 3, "parenting creates nothing");

        let kids =
            f.world.bevy_world().get::<Children>(parent).expect("the parent gained Children");
        assert_eq!(kids.len(), 2);
        assert!(children.iter().all(|child| kids.contains(child)));
    }

    #[test]
    fn clearing_a_parent_detaches_it_and_is_idempotent() {
        use bevy_ecs::hierarchy::{ChildOf, Children};

        let mut f = fixture();
        let entities = f.world.spawn_batch(&[f.position], 2).unwrap();
        let (parent, child) = (entities[0], entities[1]);

        let mut data = ids_payload(&[child.to_bits()], 0);
        data.extend_from_slice(&parent.to_bits().to_ne_bytes());
        let set = [CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one child id followed by one parent id.
        unsafe { apply(&mut f.world, &set, data.as_ptr(), data.len()) }.unwrap();
        assert!(f.world.bevy_world().get::<ChildOf>(child).is_some());

        let detach = ids_payload(&[child.to_bits()], 0);
        let clear = [CommandHeader { kind: 5, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one packed entity id.
        let outcome =
            unsafe { apply(&mut f.world, &clear, detach.as_ptr(), detach.len()) }.unwrap();

        assert_eq!(outcome.removed, 1);
        assert!(f.world.bevy_world().get::<ChildOf>(child).is_none());
        assert!(
            f.world.bevy_world().get::<Children>(parent).is_none_or(|kids| kids.is_empty()),
            "the parent's Children must be maintained by the detach too",
        );

        // Clearing again reaches the entity and finds nothing to do, which is not an error.
        // SAFETY: as above.
        let again = unsafe { apply(&mut f.world, &clear, detach.as_ptr(), detach.len()) }.unwrap();
        assert_eq!(again.removed, 1);
    }

    /// A parent that died earlier in the same frame leaves `Children` pointing at nothing, so the
    /// pair is skipped rather than half-applied.
    #[test]
    fn parenting_to_a_dead_entity_is_skipped() {
        use bevy_ecs::hierarchy::ChildOf;

        let mut f = fixture();
        let entities = f.world.spawn_batch(&[f.position], 2).unwrap();
        let (parent, child) = (entities[0], entities[1]);

        let despawn = ids_payload(&[parent.to_bits()], 0);
        let mut parenting = ids_payload(&[child.to_bits()], 0);
        parenting.extend_from_slice(&parent.to_bits().to_ne_bytes());

        let mut data = despawn;
        let parent_at = data.len();
        data.extend_from_slice(&parenting);

        let headers = [
            CommandHeader { kind: 1, archetype: 0, count: 1, data_offset: 0 },
            CommandHeader { kind: 4, archetype: 0, count: 1, data_offset: parent_at as u32 },
        ];

        // SAFETY: both payloads lie inside `data` at the offsets the headers give.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.despawned, 1);
        assert_eq!(outcome.added, 0, "the parent was gone by the time the pair applied");
        assert!(f.world.bevy_world().get::<ChildOf>(child).is_none());
    }

    #[test]
    fn spawning_at_an_existing_entity_is_rejected() {
        let mut f = fixture();
        let spec = f.world.archetypes().get(f.archetype).unwrap().clone();
        let existing = f.world.spawn_batch(&[f.position, f.velocity], 1).unwrap()[0];

        let (_, total) = spec.column_offsets(1);
        let mut data = vec![0u8; total];
        data[0..size_of::<u64>()].copy_from_slice(&existing.to_bits().to_ne_bytes());

        let headers = [CommandHeader { kind: 0, archetype: f.archetype, count: 1, data_offset: 0 }];
        // SAFETY: the payload is well formed; the id simply names an entity that already exists.
        let result = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) };

        assert!(matches!(result, Err(AbyssError::EntityAlreadyExists(_))));
    }

    /// A component with a Rust type of its own is taken away by a command and never made by one.
    ///
    /// Spawn and add carry values as bytes, and `ReflectProbe` owns a `String`: the bytes would
    /// become a heap pointer nobody allocated. So a buffer carrying one is refused whole, before
    /// anything in it runs - while a remove, which drops the value through its own type, is as
    /// ordinary as it is for anything else.
    #[test]
    fn a_rust_component_is_removed_by_a_command_and_never_made_by_one() {
        let mut f = fixture();
        let probe = f.world.component_by_name("ReflectProbe").expect("the registry knows it");

        let existing = f.world.spawn_batch(&[f.position], 1).unwrap();
        let target = existing[0];
        assert!(f.world.add_component(target.to_bits(), probe).unwrap());

        let just_probe = f.world.register_archetype(&[probe]).unwrap();
        let spec = f.world.archetypes().get(just_probe).unwrap().clone();
        let (_, total) = spec.column_offsets(1);

        for kind in [0, 2] {
            let ids = if kind == 0 { reserve(&f.world, 1) } else { vec![target.to_bits()] };
            let data = ids_payload(&ids, total);
            let headers = [CommandHeader { kind, archetype: just_probe, count: 1, data_offset: 0 }];

            // SAFETY: `data` is a live buffer at least as long as the header says.
            let result = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) };
            assert!(
                matches!(result, Err(AbyssError::ComponentNotPlainData(id)) if id == probe),
                "command kind {kind} made a probe out of bytes: {result:?}",
            );
        }

        // What an entity already had is untouched by the refusals, and a remove still works.
        let before = f.world.bevy_world().get::<crate::engine::ReflectProbe>(target).cloned();
        assert_eq!(before.map(|probe| probe.label), Some(String::from("probe")));

        let data = ids_payload(&[target.to_bits()], size_of::<u64>());
        let headers = [CommandHeader { kind: 3, archetype: just_probe, count: 1, data_offset: 0 }];
        // SAFETY: `data` is a live buffer holding the one id the header describes.
        let outcome = unsafe { apply(&mut f.world, &headers, data.as_ptr(), data.len()) }.unwrap();

        assert_eq!(outcome.removed, 1);
        assert!(f.world.bevy_world().get::<crate::engine::ReflectProbe>(target).is_none());
    }
}
