//! Components, entities and queries, and the borrow checking that keeps them safe.

use super::*;

// ---------------------------------------------------------------------------------------------
// Components
// ---------------------------------------------------------------------------------------------

/// Registers a component type described only by name and memory layout.
///
/// The component must be plain data: no destructor is ever run for it. See
/// [`abyss_core::component`] for the full contract.
///
/// # Safety
///
/// `name` must be a null-terminated UTF-8 string, and `out_component_id` valid for writing a
/// `u32`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_register(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    size: u32,
    align: u32,
    out_component_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;

        let id = handle.world.register_component(&ComponentSpec::new(name, size, align))?;
        // SAFETY: forwarded to the caller's obligation on `out_component_id`.
        unsafe { write_out(out_component_id, id, "out_component_id") }
    })
}

/// Registers a component type that also says where its fields are.
///
/// The same contract as [`abyss_component_register`], plus a field table. The table is **copied**:
/// every name is read and interned before this returns, so the caller's strings need not outlive
/// the call.
///
/// Passing `field_count` of zero is exactly [`abyss_component_register`].
///
/// # Safety
///
/// `name` must be a null-terminated UTF-8 string; `fields` must be valid for reading
/// `field_count` [`AbyssFieldDescriptor`]s, each of whose `name` is a null-terminated UTF-8
/// string live for the duration of the call; `out_component_id` must be valid for writing a
/// `u32`. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_register_described(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    size: u32,
    align: u32,
    fields: *const AbyssFieldDescriptor,
    field_count: u32,
    out_component_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `name`.
        let name = unsafe { text_arg(name, "name") }?;
        // SAFETY: forwarded to the caller's obligations on `fields`.
        let declared = unsafe { declared_fields(fields, field_count) }?;

        let id = handle
            .world
            .register_component_described(&ComponentSpec::new(name, size, align), &declared)?;

        // SAFETY: forwarded to the caller's obligation on `out_component_id`.
        unsafe { write_out(out_component_id, id, "out_component_id") }
    })
}

/// Says which fields of the declared component `component` are turns: `turns`, each the name its
/// four numbers are under, `Aim` for `Aim.X` to `Aim.W`, one to a line; empty for none. See
/// `abyss_core::world::AbyssWorld::set_component_turns`.
///
/// # Safety
///
/// `turns` must be a null-terminated UTF-8 string. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_set_turns(
    world: *mut AbyssWorldHandle,
    component: u32,
    turns: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `turns`.
        let turns = unsafe { text_arg(turns, "turns") }?;
        let named: Vec<String> =
            turns.lines().filter(|line| !line.is_empty()).map(str::to_owned).collect();
        handle.world.set_component_turns(component, &named)
    })
}

/// Reads a field table off the wire, each name copied.
///
/// # Safety
///
/// `fields` must be valid for reading `field_count` descriptors, each of whose `name` is a
/// null-terminated UTF-8 string live for the duration of the call.
pub(crate) unsafe fn declared_fields(
    fields: *const AbyssFieldDescriptor,
    field_count: u32,
) -> AbyssResult<Vec<DeclaredField>> {
    if fields.is_null() && field_count != 0 {
        return Err(AbyssError::NullArgument("fields"));
    }

    let mut declared = Vec::with_capacity(field_count as usize);
    for index in 0..field_count as usize {
        // SAFETY: the caller guarantees `fields` is valid for `field_count` descriptors.
        let field = unsafe { &*fields.add(index) };
        // SAFETY: the caller guarantees each name is a live, null-terminated string.
        let field_name = unsafe { text_arg(field.name, "field name") }?;

        declared.push(DeclaredField {
            name: field_name.to_owned(),
            offset: field.offset,
            kind: field_kind(field.kind)?,
            count: field.count,
        });
    }

    Ok(declared)
}

/// Turns a field kind off the wire into one the engine knows, rejecting anything else.
///
/// An unknown discriminant would otherwise be transmuted into a `FieldKind` the match arms do not
/// cover, which is undefined behavior rather than a wrong answer.
fn field_kind(kind: u32) -> AbyssResult<FieldKind> {
    match kind {
        0 => Ok(FieldKind::F32),
        1 => Ok(FieldKind::F64),
        2 => Ok(FieldKind::I32),
        3 => Ok(FieldKind::U32),
        4 => Ok(FieldKind::I64),
        5 => Ok(FieldKind::U64),
        6 => Ok(FieldKind::U8),
        7 => Ok(FieldKind::Bool),
        9 => Ok(FieldKind::I8),
        10 => Ok(FieldKind::I16),
        11 => Ok(FieldKind::U16),
        12 => Ok(FieldKind::Text),
        other => Err(AbyssError::InvalidFieldTable(format!("{other} is not a field kind"))),
    }
}

// ---------------------------------------------------------------------------------------------
// Entities
// ---------------------------------------------------------------------------------------------

/// Spawns `entity_count` zero-initialized entities, each carrying every listed component.
///
/// Invalidates every outstanding chunk pointer in this world.
///
/// # Safety
///
/// `component_ids` must be valid for reading `component_count` `u32`s. See also
/// [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_spawn_batch(
    world: *mut AbyssWorldHandle,
    component_ids: *const u32,
    component_count: u32,
    entity_count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let ids = unsafe { slice_from(component_ids, component_count, "component_ids") }?;

        handle.world.spawn_batch(ids, entity_count)?;
        Ok(())
    })
}

// ---------------------------------------------------------------------------------------------
// Queries
// ---------------------------------------------------------------------------------------------

/// Creates a query over the given terms, writing its handle to `out_query`.
///
/// # Safety
///
/// `terms` must be valid for reading `term_count` [`QueryTerm`]s, and `out_query` for writing one
/// pointer. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_query_create(
    world: *mut AbyssWorldHandle,
    terms: *const QueryTerm,
    term_count: u32,
    filters: *const QueryFilter,
    filter_count: u32,
    out_query: *mut *mut AbyssQueryHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let terms = unsafe { slice_from(terms, term_count, "terms") }?;
        // SAFETY: as above.
        let filters = unsafe { slice_from(filters, filter_count, "filters") }?;

        let query = Query::new(&handle.world, terms, filters)?;
        let boxed = Box::new(AbyssQueryHandle { query });
        // SAFETY: forwarded to the caller's obligation on `out_query`.
        unsafe { write_out(out_query, Box::into_raw(boxed), "out_query") }
    })
}

/// Marks a query a predicted system's (`predicted` non-zero), or no longer: on a player's machine it
/// then sees only the copies that player predicts. See `abyss_core::net::prediction`.
///
/// # Safety
///
/// `query` must be a handle from [`abyss_query_create`] that has not been destroyed.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_query_set_predicted(
    query: *mut AbyssQueryHandle,
    predicted: u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let query_handle = unsafe { query_mut(query) }?;
        query_handle.query.set_predicted(predicted != 0);
        Ok(())
    })
}

/// Destroys a query. Null is a no-op.
///
/// # Safety
///
/// `query` must be null, or a handle from [`abyss_query_create`] that has not been destroyed.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_query_destroy(query: *mut AbyssQueryHandle) {
    if query.is_null() {
        return;
    }
    // SAFETY: the caller guarantees this pointer came from `Box::into_raw` in
    // `abyss_query_create` and has not already been reclaimed.
    drop(unsafe { Box::from_raw(query) });
}

/// Resolves the query against the world's current shape.
///
/// On success `out_chunks` points to `out_chunk_count` [`Chunk`]s owned by the query. They stay
/// valid until the next resolve on this query, the query's destruction, or any structural change
/// to the world, whichever comes first. `out_version` receives the world version the chunks were
/// resolved against, so the caller can detect invalidation without a second call.
///
/// # Safety
///
/// Each out-parameter must be valid for writing its type. See also [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_query_resolve(
    world: *mut AbyssWorldHandle,
    query: *mut AbyssQueryHandle,
    out_chunks: *mut *const Chunk,
    out_chunk_count: *mut u32,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let world_handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let query_handle = unsafe { query_mut(query) }?;

        query_handle.query.resolve(&mut world_handle.world)?;
        let chunks = query_handle.query.chunks(&world_handle.world)?;

        // SAFETY: forwarded to the caller's obligations on the out-parameters.
        unsafe {
            write_out(out_chunks, chunks.as_ptr(), "out_chunks")?;
            write_out(out_chunk_count, chunks.len() as u32, "out_chunk_count")?;
            write_out(out_version, query_handle.query.stamp(), "out_version")
        }
    })
}

/// Bumps the change tick of every write-access column in the query's resolved chunks.
///
/// Writes made through chunk pointers bypass Bevy's change detection. Calling this after a system
/// has run restores what `Changed<T>` filters expect to see.
///
/// # Safety
///
/// See [`abyss_world_create`] and [`abyss_query_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_query_mark_changed(
    world: *mut AbyssWorldHandle,
    query: *mut AbyssQueryHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let world_handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let query_handle = unsafe { query_mut(query) }?;

        query_handle.query.mark_changed(&mut world_handle.world)
    })
}

/// Releases the borrows a query holds in the world's ledger.
///
/// A no-op when borrow checking is disabled. Callers driving queries directly should call this
/// when they are finished with the chunks; code running inside a registered system has its
/// borrows scoped for it.
///
/// # Safety
///
/// See [`abyss_world_create`] and [`abyss_query_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_query_release(
    world: *mut AbyssWorldHandle,
    query: *mut AbyssQueryHandle,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let world_handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let query_handle = unsafe { query_mut(query) }?;

        query_handle.query.release(&mut world_handle.world);
        Ok(())
    })
}

// ---------------------------------------------------------------------------------------------
// Borrow checking
// ---------------------------------------------------------------------------------------------

/// Turns development-time borrow checking on or off. Off by default.
///
/// When on, resolving a query takes borrows of the components its terms name, and a resolve that
/// would alias an outstanding borrow fails instead of handing out overlapping spans. See
/// [`abyss_core::borrow`] for why this is opt-in.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_set_borrow_checking(
    world: *mut AbyssWorldHandle,
    enabled: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.borrows_mut().set_enabled(enabled != 0);
        Ok(())
    })
}

/// Writes 1 to `out_enabled` when borrow checking is active, 0 otherwise.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_enabled` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_borrow_checking(
    world: *mut AbyssWorldHandle,
    out_enabled: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let enabled = u32::from(handle.world.borrows().is_enabled());
        // SAFETY: as above.
        unsafe { write_out(out_enabled, enabled, "out_enabled") }
    })
}
