//! Engine-owned components and systems, native system bodies, archetypes and deferred commands,
//! resources, and the schedule.

use super::*;

// ---------------------------------------------------------------------------------------------
// Engine-owned components and systems
// ---------------------------------------------------------------------------------------------

/// Looks up a component the engine declares itself, writing its id and layout.
///
/// The size and alignment come back so the managed side can check its mirror struct rather than
/// assume it. That check is the whole reason a component declared in Rust is safe to read from C#:
/// without it, a field reordered on one side would be a silent misread on the other.
///
/// # Safety
///
/// `name` must be a live, null-terminated UTF-8 string, and each out-parameter valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_engine_component_lookup(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_component_id: *mut u32,
    out_size: *mut u32,
    out_align: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let component = handle.world.engine_component(name)?;

        // SAFETY: forwarded to the caller's obligations on the out-parameters.
        unsafe {
            write_out(out_component_id, component.id, "out_component_id")?;
            write_out(out_size, component.size, "out_size")?;
            write_out(out_align, component.align, "out_align")
        }
    })
}

/// One field of a component, as it crosses the boundary.
///
/// Crosses by value, so its layout is part of the ABI.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct AbyssFieldDescriptor {
    /// Null-terminated field name, pointing into static storage and valid for the process.
    pub name: *const c_char,
    /// Byte offset from the start of the component.
    pub offset: u32,
    /// [`abyss_core::FieldKind`] as its ABI representation.
    pub kind: u32,
    /// How many values: 1 for a scalar, `N` for an `[T; N]`.
    pub count: u32,
}

/// Writes what a component is, as `COMPONENT_IS_*` bits, and zero to `out_found` if the id names
/// nothing.
///
/// What a caller has to know before touching a component, answered in one crossing: whether Rust
/// code might be watching it, so writes must be published through Bevy's change ticks
/// (`abyss_core::inspect::COMPONENT_IS_RUST`); whether a value of it can be made from bytes
/// (`COMPONENT_IS_PLAIN_DATA`); whether it is one of the engine's own (`COMPONENT_IS_ENGINE`);
/// whether Bevy works it out for itself (`COMPONENT_IS_COMPUTED`); whether it can be added with a
/// starting value (`COMPONENT_CAN_BE_ADDED`); and whether its table leaves part of it out
/// (`COMPONENT_IS_PARTIAL`).
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_traits(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_traits: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let traits = handle.world.component_traits(component);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_traits, traits.unwrap_or(0), "out_traits")?;
            write_out(out_found, u32::from(traits.is_some()), "out_found")
        }
    })
}

/// Finds a component by name - the engine's, one declared from C#, or any Bevy's type registry
/// knows - and writes its id, size and alignment.
///
/// The binding counterpart of [`abyss_component_by_name`]: a name that finds nothing is an error
/// here, because a caller binding a component by name has nothing to fall back on, where a scene
/// naming one the game lacks has a note to write. A registry type this world has never stored is
/// given an id on the way, so a query can be built over it before anything carries one.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and every out pointer
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_lookup(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_component: *mut u32,
    out_size: *mut u32,
    out_align: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let (component, size, align) = handle.world.component_lookup(name)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_component, component, "out_component")?;
            write_out(out_size, size, "out_size")?;
            write_out(out_align, align, "out_align")
        }
    })
}

/// Puts a component on an entity with a starting value, writing non-zero to `out_added` if it did.
///
/// The type's own default for a component with a Rust type - Bevy's, a plugin's - and zeroes for
/// one declared from C#. An entity that already carries the component is left as it is and
/// `out_added` is zero. See `abyss_core::world::AbyssWorld::add_component`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_added` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_component_add(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_added: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let added = handle.world.add_component(entity, component)?;

        // SAFETY: forwarded to the caller's obligation on `out_added`.
        unsafe { write_out(out_added, u32::from(added), "out_added") }
    })
}

/// Writes every component that could be added to an entity into `out`, one to a line as
/// `name<TAB>crate<LF>`, null-terminated UTF-8.
///
/// See `abyss_core::world::AbyssWorld::addable_components`. The same shape as
/// [`abyss_entity_name`]: `out_written` always says how many bytes the whole list needs, so a
/// caller asks with a null buffer and again with one that fits, and `out_count` how many lines.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_components_addable(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let addable = handle.world.addable_components()?;

        let mut text = String::new();
        for (name, module) in &addable {
            text.push_str(name);
            text.push('\t');
            text.push_str(module);
            text.push('\n');
        }

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_text(&text, out, capacity, out_written)?;
            write_out(out_count, addable.len() as u32, "out_count")
        }
    })
}

/// Writes the enums a component holds into `out`, as JSON: an array of `{"path", "variants"}`,
/// each variant `{"name", "value"}` with the value choosing it gives, or `null` where there is
/// none. See `abyss_core::choice`.
///
/// Two calls, as for [`abyss_components_addable`]: `out_written` always receives the bytes needed.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_choices(
    world: *mut AbyssWorldHandle,
    component: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.component_choices_json(component)?;

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes the paths of the fields inside a component that Bevy works out for itself into `out`, as
/// a JSON array - `["computed"]` for a camera, `[]` for most. A path covers every field under it.
/// See `abyss_core::computed::computed_fields`.
///
/// # Safety
///
/// As [`abyss_component_choices`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_computed_fields(
    world: *mut AbyssWorldHandle,
    component: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = abyss_core::computed::fields_json(handle.world.computed_fields(component)?);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes what a component's fields say about themselves into `out`, as a JSON array of
/// `{"field", "range"?, "tooltip"?, "hidden"?, "was"?}`, the field and its old name dotted as a
/// scene writes them - `[]` for most, and for every component declared from C#. See
/// `abyss_core::hint::hints_of`.
///
/// # Safety
///
/// As [`abyss_component_choices`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_hints(
    world: *mut AbyssWorldHandle,
    component: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = abyss_core::hint::hints_json(&handle.world.field_hints(component)?);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes the value of every enum one entity's component holds into `out`, as a JSON object from
/// each path to its value as Bevy's reflection writes it. See `abyss_core::choice::read`.
///
/// # Safety
///
/// As [`abyss_component_choices`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_choices(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let values = handle.world.read_choices(entity, component)?;
        let text = abyss_core::choice::values_json(&values);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Sets the enum at `path` in one entity's component to `value`, JSON as Bevy's reflection writes
/// one. See `abyss_core::choice::write`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `value` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_choice_set(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    path: *const c_char,
    value: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligations on `path` and `value`.
        let (path, value) = unsafe { (text_arg(path, "path")?, text_arg(value, "value")?) };

        handle.world.write_choice(entity, component, path, value)
    })
}

/// Takes components off an entity and keeps them under `token`, writing how many it took to
/// `out_taken`. See `abyss_core::world::AbyssWorld::take_components`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `components` must be valid for reading `count` ids, and
/// `out_taken` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_components_take(
    world: *mut AbyssWorldHandle,
    entity: u64,
    components: *const u32,
    count: u32,
    token: u64,
    out_taken: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let ids: &[u32] = if count == 0 {
            &[]
        } else if components.is_null() {
            return Err(AbyssError::NullArgument("components"));
        } else {
            // SAFETY: the caller guarantees `components` is valid for `count` ids.
            unsafe { slice::from_raw_parts(components, count as usize) }
        };

        let taken = handle.world.take_components(entity, ids, token)?;
        // SAFETY: forwarded to the caller's obligation on `out_taken`.
        unsafe { write_out(out_taken, taken, "out_taken") }
    })
}

/// Puts back on an entity what `abyss_entity_components_take` kept under `token`, writing how many
/// it put back to `out_restored`. See `abyss_core::world::AbyssWorld::restore_components`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_restored` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_components_restore(
    world: *mut AbyssWorldHandle,
    entity: u64,
    token: u64,
    out_restored: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let restored = handle.world.restore_components(entity, token)?;
        // SAFETY: forwarded to the caller's obligation on `out_restored`.
        unsafe { write_out(out_restored, restored, "out_restored") }
    })
}

/// Sets components of an entity back to what adding them starts them as, keeping what each held
/// under `token` for `abyss_entity_components_undo_reset`, and writes how many it reset to
/// `out_reset`. See `abyss_core::world::AbyssWorld::reset_components`.
///
/// Structural: every chunk pointer is stale after.
///
/// # Safety
///
/// See [`abyss_world_create`]; `components` must be valid for reading `count` ids, and
/// `out_reset` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_components_reset(
    world: *mut AbyssWorldHandle,
    entity: u64,
    components: *const u32,
    count: u32,
    token: u64,
    out_reset: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let ids: &[u32] = if count == 0 {
            &[]
        } else if components.is_null() {
            return Err(AbyssError::NullArgument("components"));
        } else {
            // SAFETY: the caller guarantees `components` is valid for `count` ids.
            unsafe { slice::from_raw_parts(components, count as usize) }
        };

        let reset = handle.world.reset_components(entity, ids, token)?;
        // SAFETY: forwarded to the caller's obligation on `out_reset`.
        unsafe { write_out(out_reset, reset, "out_reset") }
    })
}

/// Puts what `abyss_entity_components_reset` kept under `token` back over an entity's components,
/// writing how many it put back to `out_restored`. See
/// `abyss_core::world::AbyssWorld::undo_reset`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_restored` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_components_undo_reset(
    world: *mut AbyssWorldHandle,
    entity: u64,
    token: u64,
    out_restored: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let restored = handle.world.undo_reset(entity, token)?;
        // SAFETY: forwarded to the caller's obligation on `out_restored`.
        unsafe { write_out(out_restored, restored, "out_restored") }
    })
}

/// Takes an entity and everything under it out of the world, kept under `token` to be put back:
/// what the hierarchy's Delete does. Where it was goes to `out_parent` and `out_before`, zero for
/// none, and how many entities went to `out_count`. See
/// `abyss_core::world::AbyssWorld::take_entities`.
///
/// Returns [`AbyssError::InvalidPlacement`] for the engine's own and [`AbyssError::EntityNotFound`]
/// for an entity that is not there; nothing is taken then.
///
/// Structural: every chunk pointer is stale after.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_parent` and `out_before` must be valid for writing a `u64`,
/// and `out_count` for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_take(
    world: *mut AbyssWorldHandle,
    entity: u64,
    token: u64,
    out_parent: *mut u64,
    out_before: *mut u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        if out_parent.is_null() {
            return Err(AbyssError::NullArgument("out_parent"));
        }
        if out_before.is_null() {
            return Err(AbyssError::NullArgument("out_before"));
        }
        if out_count.is_null() {
            return Err(AbyssError::NullArgument("out_count"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (parent, before, count) = handle.world.take_entities(entity, token)?;

        // SAFETY: each checked non-null above, and the caller guarantees they are writable.
        unsafe {
            write_out(out_parent, parent, "out_parent")?;
            write_out(out_before, before, "out_before")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// Keeps an entity and everything under it under `token` as [`abyss_entities_take`] does, and
/// leaves them in the world: what [`abyss_entities_put_back`] then spawns is a copy of them, which
/// is what the hierarchy's Duplicate makes. Writes what `abyss_entities_take` writes. See
/// `abyss_core::world::AbyssWorld::keep_entities`.
///
/// Returns [`AbyssError::InvalidPlacement`] for the engine's own and [`AbyssError::EntityNotFound`]
/// for an entity that is not there; nothing is kept then.
///
/// # Safety
///
/// As for [`abyss_entities_take`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_keep(
    world: *mut AbyssWorldHandle,
    entity: u64,
    token: u64,
    out_parent: *mut u64,
    out_before: *mut u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        if out_parent.is_null() {
            return Err(AbyssError::NullArgument("out_parent"));
        }
        if out_before.is_null() {
            return Err(AbyssError::NullArgument("out_before"));
        }
        if out_count.is_null() {
            return Err(AbyssError::NullArgument("out_count"));
        }

        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (parent, before, count) = handle.world.keep_entities(entity, token)?;

        // SAFETY: each checked non-null above, and the caller guarantees they are writable.
        unsafe {
            write_out(out_parent, parent, "out_parent")?;
            write_out(out_before, before, "out_before")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// Lets go of what is kept under `token`, writing non-zero to `out_forgotten` if anything was. See
/// `abyss_core::world::AbyssWorld::forget_entities`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_forgotten` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_forget(
    world: *mut AbyssWorldHandle,
    token: u64,
    out_forgotten: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let forgotten = handle.world.forget_entities(token);

        // SAFETY: forwarded to the caller's obligation on `out_forgotten`.
        unsafe { write_out(out_forgotten, u32::from(forgotten), "out_forgotten") }
    })
}

/// Puts back what [`abyss_entities_take`] kept under `token`, each as a new entity, and keeps it
/// for next time. Each is written to `out_pairs` as its old id and its new one, the one taken
/// first first, which has no parent until it is given one; how many to `out_count`. See
/// `abyss_core::world::AbyssWorld::put_back_entities`.
///
/// With room for fewer pairs than that in `capacity`, nothing is put back and only the count is
/// written: a call with none learns it. A token nothing is kept under writes zero.
///
/// Structural: every chunk pointer is stale after.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_pairs` must be null or valid for writing `capacity` pairs of
/// `u64`, and `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_put_back(
    world: *mut AbyssWorldHandle,
    token: u64,
    out_pairs: *mut u64,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.taken_count(token);

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }?;

        if capacity < count || count == 0 {
            return Ok(());
        }
        if out_pairs.is_null() {
            return Err(AbyssError::NullArgument("out_pairs"));
        }

        let back = handle.world.put_back_entities(token)?;
        for (at, (was, is)) in back.into_iter().enumerate() {
            // SAFETY: `at` is below `count`, which fits in `capacity` pairs, and the caller
            // guarantees the buffer is valid for that many.
            unsafe {
                out_pairs.add(at * 2).write(was);
                out_pairs.add(at * 2 + 1).write(is);
            }
        }

        Ok(())
    })
}

/// Writes what is kept under `token` into `out`, as JSON: the components whose values could not be
/// kept, by name, and every component the entities carried, by id -
/// `{"unkept":[],"components":[3]}`. See `abyss_core::snapshot::Taken::report_json`. Two calls, as
/// for [`abyss_component_choices`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_taken_report(
    world: *mut AbyssWorldHandle,
    token: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.taken_report(token);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Takes a component off an entity, writing non-zero to `out_removed` if it was there.
///
/// Only that component: what it required stays, which is the caller's to decide about. Taking
/// `Disabled` off brings back what was under the entity. See
/// `abyss_core::world::AbyssWorld::remove_component`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_removed` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_component_remove(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_removed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let removed = handle.world.remove_component(entity, component)?;

        // SAFETY: forwarded to the caller's obligation on `out_removed`.
        unsafe { write_out(out_removed, u32::from(removed), "out_removed") }
    })
}

/// Looks up a system by its display name, writing its id to `out_system_id`.
///
/// Useful for the engine's own systems, which are registered before any caller's and so are the
/// first holder of their name.
///
/// # Safety
///
/// `name` must be a live, null-terminated UTF-8 string, and `out_system_id` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_lookup(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_system_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let id = handle.world.system_by_name(name)?;
        // SAFETY: forwarded to the caller's obligation on `out_system_id`.
        unsafe { write_out(out_system_id, id, "out_system_id") }
    })
}

/// Runs a hosted Bevy system, applying its deferred buffers before returning.
///
/// # This call owns the world for its duration
///
/// Unlike a native body, which takes only chunks, a hosted system needs `&mut World` - so nothing
/// else may be touching this world while it runs, including another system's body dereferencing
/// chunk pointers. The caller is responsible for that; the managed scheduler arranges it by making
/// a hosted system a barrier that nothing overlaps.
///
/// # Safety
///
/// `world` must be null or a live pointer from [`abyss_world_create`], and no chunk pointer
/// resolved from it may be in use on another thread.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_run(world: *mut AbyssWorldHandle, system_id: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.run_bevy_system(system_id)
    })
}

// ---------------------------------------------------------------------------------------------
// Native system bodies
// ---------------------------------------------------------------------------------------------
//
// None of these take a world handle, and that is deliberate rather than an oversight.
//
// Bodies are code, not world state. A body runs on a scheduler worker thread at the same time as
// other systems are resolving queries - which takes `&mut AbyssWorld` - so a body holding a shared
// reference to the same world would alias an exclusive one. No amount of care inside the body
// would make that sound. Taking only the chunks the caller already resolved removes the question:
// a body touches nothing shared, so it needs no lock and can overlap anything the conflict graph
// says it may.

/// Looks up a native body by name, writing its id to `out_body`.
///
/// # Safety
///
/// `name` must be a live, null-terminated UTF-8 string, and `out_body` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_native_body_lookup(name: *const c_char, out_body: *mut u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let body = native::lookup_body(name)?;
        // SAFETY: forwarded to the caller's obligation on `out_body`.
        unsafe { write_out(out_body, body, "out_body") }
    })
}

/// Writes the columns a body expects into `out_columns`, and their count to `out_count`.
///
/// The count is written even when `capacity` is too small, so a caller can size a buffer with one
/// call and fill it with a second.
///
/// # Safety
///
/// `out_columns` must be valid for writing `capacity` [`NativeColumn`]s, and `out_count` for
/// writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_native_body_columns(
    body: u32,
    out_columns: *mut NativeColumn,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        let columns = native::body_columns(body)?;

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, columns.len() as u32, "out_count") }?;

        if columns.len() as u32 > capacity {
            // Not an error: the caller asked how many there are, and now knows.
            return Ok(());
        }

        if !columns.is_empty() {
            if out_columns.is_null() {
                return Err(AbyssError::NullArgument("out_columns"));
            }
            // SAFETY: checked non-null, and the caller guarantees room for `capacity` columns,
            // which the branch above proved is at least `columns.len()`.
            unsafe {
                ptr::copy_nonoverlapping(columns.as_ptr(), out_columns, columns.len());
            }
        }

        Ok(())
    })
}

/// Runs a native body over already-resolved chunks.
///
/// # Safety
///
/// `chunks` must be valid for reading `chunk_count` [`Chunk`]s, and every chunk's columns must
/// match the body's declared [`NativeColumn`]s - same count, same element sizes, writable where
/// the body writes - and be valid for that chunk's row count. The caller establishes this by
/// comparing the system's terms against [`abyss_native_body_columns`] when the system is added;
/// there is no way to check it here, because a chunk carries no element sizes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_native_body_run(
    body: u32,
    chunks: *const Chunk,
    chunk_count: u32,
    delta_time: f32,
    frame: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let chunks = unsafe { slice_from(chunks, chunk_count, "chunks") }?;
        let context = NativeContext::new(chunks, delta_time, frame);

        // SAFETY: forwarded to the caller's obligation that the chunks match the body's columns.
        unsafe { native::run_body(body, &context) }
    })
}

// ---------------------------------------------------------------------------------------------
// Archetypes and deferred commands
// ---------------------------------------------------------------------------------------------

/// Registers a component set for commands to use, writing its id to `out_archetype`.
///
/// # Safety
///
/// `component_ids` must be valid for reading `count` `u32`s and `out_archetype` for writing a
/// `u32`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_archetype_register(
    world: *mut AbyssWorldHandle,
    component_ids: *const u32,
    count: u32,
    out_archetype: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let ids = unsafe { slice_from(component_ids, count, "component_ids") }?;

        let id = handle.world.register_archetype(ids)?;
        // SAFETY: forwarded to the caller's obligation on `out_archetype`.
        unsafe { write_out(out_archetype, id, "out_archetype") }
    })
}

/// Writes the byte offset of each component's column, and the payload's total size, for a spawn
/// command of `entity_count` entities.
///
/// The layout rule is deterministic, so a caller may compute it itself; this exists so a caller
/// does not have to, and so the two can be checked against each other.
///
/// # Safety
///
/// `out_offsets` must be valid for writing one `u32` per component in the archetype, and
/// `out_total_bytes` for writing a `u32`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_archetype_layout(
    world: *mut AbyssWorldHandle,
    archetype: u32,
    entity_count: u32,
    out_offsets: *mut u32,
    out_total_bytes: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let spec = handle.world.archetypes().get(archetype)?;
        let (offsets, total) = spec.column_offsets(entity_count as usize);

        // The empty set has no columns, so there is nothing to write and nowhere a caller had to
        // make room for.
        if out_offsets.is_null() && !offsets.is_empty() {
            return Err(AbyssError::NullArgument("out_offsets"));
        }

        for (i, offset) in offsets.iter().enumerate() {
            // SAFETY: the caller guarantees `out_offsets` is writable for one `u32` per
            // component, and `offsets` has exactly that many entries.
            unsafe { out_offsets.add(i).write(*offset as u32) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_total_bytes`.
        unsafe { write_out(out_total_bytes, total as u32, "out_total_bytes") }
    })
}

/// Writes the number of components in an archetype to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_archetype_component_count(
    world: *mut AbyssWorldHandle,
    archetype: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.archetypes().get(archetype)?.len() as u32;
        // SAFETY: as above.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// Reserves entity ids that a later spawn command will create.
///
/// The ids come back immediately, so a caller knows what it created before the frame ends and can
/// store or reference it. The entities themselves appear when the buffer is applied.
///
/// A reserved id that is never spawned at and never released is gone for good, so a caller that
/// abandons a recorded spawn must pass its ids to [`abyss_entities_release`].
///
/// # Safety
///
/// `out_entities` must be valid for writing `count` `u64`s. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_reserve(
    world: *mut AbyssWorldHandle,
    count: u32,
    out_entities: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if count == 0 {
            return Ok(());
        }

        if out_entities.is_null() {
            return Err(AbyssError::NullArgument("out_entities"));
        }

        let reserved = abyss_core::command::reserve(&handle.world, count);

        // SAFETY: the caller guarantees `out_entities` is writable for `count` ids, and `reserve`
        // returns exactly that many.
        unsafe { ptr::copy_nonoverlapping(reserved.as_ptr(), out_entities, reserved.len()) };
        Ok(())
    })
}

/// Returns reserved ids that will not be used, so they can be handed out again.
///
/// # Safety
///
/// `entities` must be valid for reading `count` `u64`s. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entities_release(
    world: *mut AbyssWorldHandle,
    entities: *const u64,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let ids = unsafe { slice_from(entities, count, "entities") }?;

        abyss_core::command::release(&mut handle.world, ids);
        Ok(())
    })
}

/// Applies a recorded command buffer, creating and removing entities.
///
/// This is the only way to change the world's shape from a running system. Commands are recorded
/// into the caller's own memory and handed over in one call, so spawning a thousand entities
/// costs one boundary crossing rather than a thousand.
///
/// The whole buffer is validated before any command is applied: a malformed buffer changes
/// nothing, because a half-applied frame would be far harder to reason about than a rejected one.
///
/// # Safety
///
/// `headers` must be valid for reading `header_count` [`CommandHeader`]s, `data` for reading
/// `data_len` bytes, and each command's payload must hold values matching its archetype.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_commands_apply(
    world: *mut AbyssWorldHandle,
    headers: *const CommandHeader,
    header_count: u32,
    data: *const u8,
    data_len: u32,
    out_outcome: *mut CommandOutcome,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let headers = unsafe { slice_from(headers, header_count, "headers") }?;

        // SAFETY: as above; `abyss_core::command::apply` validates every command's payload
        // against `data_len` before dereferencing any of it.
        let outcome = unsafe {
            abyss_core::command::apply(&mut handle.world, headers, data, data_len as usize)
        }?;

        // SAFETY: forwarded to the caller's obligation on `out_outcome`.
        unsafe { write_out(out_outcome, outcome, "out_outcome") }
    })
}

// ---------------------------------------------------------------------------------------------
// Resources
// ---------------------------------------------------------------------------------------------

/// Registers a resource type by name and memory layout, writing its id to `out_resource_id`.
///
/// Registration does not supply a value; call [`abyss_resource_insert`] for that. The two are
/// separate so a system can declare access to a resource before anything has provided one.
///
/// # Safety
///
/// `name` must be a null-terminated UTF-8 string and `out_resource_id` valid for writing a `u32`.
/// See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_resource_register(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    size: u32,
    align: u32,
    out_resource_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let id = handle.world.register_resource(&ComponentSpec::new(name, size, align))?;
        // SAFETY: forwarded to the caller's obligation on `out_resource_id`.
        unsafe { write_out(out_resource_id, id, "out_resource_id") }
    })
}

/// Gives the resource a zero-initialized value, replacing any existing one.
///
/// Invalidates outstanding pointers: the first insertion spawns the entity that holds the value.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_resource_insert(
    world: *mut AbyssWorldHandle,
    resource_id: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.insert_resource(resource_id)
    })
}

/// Removes the resource's value, writing 1 to `out_removed` if there was one.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_removed` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_resource_remove(
    world: *mut AbyssWorldHandle,
    resource_id: u32,
    out_removed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let removed = u32::from(handle.world.remove_resource(resource_id)?);
        // SAFETY: as above.
        unsafe { write_out(out_removed, removed, "out_removed") }
    })
}

/// Removes the resource's value and the entity it was held on, which a removal keeps for the next
/// value, writing 1 to `out_removed` if it had a value: what a registration is let go of with. See
/// `AbyssWorld::forget_resource`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_removed` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_resource_forget(
    world: *mut AbyssWorldHandle,
    resource_id: u32,
    out_removed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let removed = u32::from(handle.world.forget_resource(resource_id)?);
        // SAFETY: as above.
        unsafe { write_out(out_removed, removed, "out_removed") }
    })
}

/// Writes 1 to `out_present` when the resource currently holds a value.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_present` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_resource_has(
    world: *mut AbyssWorldHandle,
    resource_id: u32,
    out_present: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.validate_resource(resource_id)?;
        let present = u32::from(handle.world.has_resource(resource_id));
        // SAFETY: as above.
        unsafe { write_out(out_present, present, "out_present") }
    })
}

/// Fetches pointers to several resources at once, taking the borrows the terms declare.
///
/// Batched because a system resolves every resource it declared at once, and a call per resource
/// per frame would bring back the per-item boundary cost the engine is designed to avoid. Each
/// pointer is valid until the world changes shape.
///
/// Terms rather than bare ids because a borrow must know whether it is shared or exclusive. The
/// system already declared that to [`abyss_system_register`], so the caller restates what it has
/// rather than inventing anything.
///
/// Call [`abyss_resource_release`] with the same terms when finished. A conflicting borrow fails
/// the call and takes nothing, so a caller that handles the error has nothing to unwind.
///
/// # Safety
///
/// `resources` must be valid for reading `count` [`ResourceTerm`]s, and `out_pointers` for
/// writing `count` pointers. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_resource_pointers(
    world: *mut AbyssWorldHandle,
    resources: *const ResourceTerm,
    count: u32,
    out_pointers: *mut *mut u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let terms = unsafe { slice_from(resources, count, "resources") }?;

        if terms.is_empty() {
            return Ok(());
        }

        if out_pointers.is_null() {
            return Err(AbyssError::NullArgument("out_pointers"));
        }

        // SAFETY: the caller guarantees `out_pointers` is valid for writing `count` pointers,
        // which is exactly the length of `terms`.
        let out = unsafe { slice::from_raw_parts_mut(out_pointers, terms.len()) };

        handle.world.resource_pointers(terms, out)
    })
}

/// Releases the borrows [`abyss_resource_pointers`] took for the same terms.
///
/// A no-op when borrow checking is disabled. Callers fetching resource pointers directly should
/// call this when they are finished with them; code running inside a registered system has its
/// resource borrows scoped for it, exactly as its component borrows are.
///
/// # Safety
///
/// `resources` must be valid for reading `count` [`ResourceTerm`]s. See also
/// [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_resource_release(
    world: *mut AbyssWorldHandle,
    resources: *const ResourceTerm,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let terms = unsafe { slice_from(resources, count, "resources") }?;

        handle.world.release_resources(terms);
        Ok(())
    })
}

// ---------------------------------------------------------------------------------------------
// Systems and schedule validation
// ---------------------------------------------------------------------------------------------

/// Registers a system by the access it declares, writing its id to `out_system_id`.
///
/// The terms and filters are validated exactly as a query's would be, so a system whose shape a
/// query would reject is refused at registration rather than mid-frame.
///
/// # Safety
///
/// `name` must be a null-terminated UTF-8 string; `terms` and `filters` must be valid for reading
/// their stated counts. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_register(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    terms: *const QueryTerm,
    term_count: u32,
    filters: *const QueryFilter,
    filter_count: u32,
    resources: *const ResourceTerm,
    resource_count: u32,
    out_system_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        // SAFETY: forwarded to the caller's obligations.
        let terms = unsafe { slice_from(terms, term_count, "terms") }?;
        // SAFETY: as above.
        let filters = unsafe { slice_from(filters, filter_count, "filters") }?;

        // SAFETY: forwarded to the caller's obligations.
        let resources = unsafe { slice_from(resources, resource_count, "resources") }?;

        let spec = SystemSpec::new(name, terms.to_vec(), filters.to_vec())
            .with_resources(resources.to_vec());
        let id = handle.world.register_system(&spec)?;

        // SAFETY: forwarded to the caller's obligation on `out_system_id`.
        unsafe { write_out(out_system_id, id, "out_system_id") }
    })
}

/// Removes every registered system. System ids are not stable across this call.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_clear(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.clear_systems();
        Ok(())
    })
}

/// Removes every system registered after the first `count`, and keeps those with their ids; the
/// engine's own are kept whatever `count` is. See
/// `abyss_core::world::AbyssWorld::clear_systems_after`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_clear_after(world: *mut AbyssWorldHandle, count: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.clear_systems_after(count);
        Ok(())
    })
}

/// Writes the number of registered systems to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_count(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.systems().len() as u32;
        // SAFETY: as above.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// Writes 1 to `out_compatible` when the two systems may be in flight at the same time.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_compatible` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_system_compatible(
    world: *mut AbyssWorldHandle,
    first: u32,
    second: u32,
    out_compatible: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let compatible = u32::from(handle.world.systems().are_compatible(first, second)?);
        // SAFETY: as above.
        unsafe { write_out(out_compatible, compatible, "out_compatible") }
    })
}

/// Computes the conflict graph over every registered system.
///
/// On success `out_conflicts` points to `out_count` [`AbyssSystemConflict`]s owned by the world,
/// valid until the next call to this function or the world's destruction. Systems *not* joined by
/// a conflict may run concurrently; this is deliberately a graph rather than a stage assignment,
/// so an executor can start any system whose neighbors are idle instead of waiting on a barrier.
///
/// # Safety
///
/// Both out-parameters must be valid for writing their type. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_schedule_conflicts(
    world: *mut AbyssWorldHandle,
    out_conflicts: *mut *const AbyssSystemConflict,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let conflicts = handle.world.systems().conflicts();

        handle.conflicts.clear();
        handle.conflict_components.clear();

        // Pass 1: flatten every component list. No pointer into `conflict_components` may be
        // taken yet, because each push can reallocate it.
        let mut spans = Vec::with_capacity(conflicts.len());
        for conflict in &conflicts {
            let start = handle.conflict_components.len();
            handle.conflict_components.extend_from_slice(&conflict.components);
            spans.push((start, conflict.components.len()));
        }

        // Pass 2: the backing store is final, so interior pointers are now stable.
        let base = handle.conflict_components.as_ptr();
        for (conflict, (start, len)) in conflicts.iter().zip(spans) {
            handle.conflicts.push(AbyssSystemConflict {
                // SAFETY: `start` is an index into `conflict_components`, which pass 1 filled to
                // at least `start + len` entries.
                components: unsafe { base.add(start) },
                first_system: conflict.first,
                second_system: conflict.second,
                component_count: len as u32,
                total: u32::from(conflict.total),
            });
        }

        // SAFETY: forwarded to the caller's obligations on the out-parameters.
        unsafe {
            write_out(out_conflicts, handle.conflicts.as_ptr(), "out_conflicts")?;
            write_out(out_count, handle.conflicts.len() as u32, "out_count")
        }
    })
}
