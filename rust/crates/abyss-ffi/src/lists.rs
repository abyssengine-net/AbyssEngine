//! Lists: components declared from C# that each hold a list of items. See [`abyss_core::list`].

use super::*;

use abyss_core::list::ListHeader;

/// Registers a list component declared from C#: `name`, whose items are `item_size` bytes aligned
/// to `item_align`, with `field_count` fields in each, copied as
/// [`abyss_component_register_described`] copies a component's.
///
/// # Safety
///
/// As [`abyss_component_register_described`], with `out_component_id` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_list_register(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    item_size: u32,
    item_align: u32,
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

        let id = handle.world.register_list(name, item_size, item_align, &declared)?;

        // SAFETY: forwarded to the caller's obligation on `out_component_id`.
        unsafe { write_out(out_component_id, id, "out_component_id") }
    })
}

/// Writes what one item of a list component is: its size, its alignment, and as many of its fields
/// as `capacity` holds into `out_fields`, as [`abyss_component_fields`] does; `out_total` is how
/// many it has.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_fields` must be null or valid for writing `capacity`
/// [`AbyssFieldDescriptor`]s, and each other out pointer valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_list_item(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_size: *mut u32,
    out_align: *mut u32,
    out_fields: *mut AbyssFieldDescriptor,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let item =
            handle.world.list_item(component).ok_or(AbyssError::ComponentNotAList(component))?;
        let written = (item.fields.len() as u32).min(capacity);

        if !out_fields.is_null() {
            for (i, field) in item.fields.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_fields` is
                // valid for that many descriptors.
                unsafe {
                    out_fields.add(i).write(AbyssFieldDescriptor {
                        name: field.name.as_ptr(),
                        offset: field.offset,
                        kind: field.kind as u32,
                        count: field.count,
                    });
                }
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out values.
        unsafe {
            write_out(out_size, item.size, "out_size")?;
            write_out(out_align, item.align, "out_align")?;
            write_out(out_written, if out_fields.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, item.fields.len() as u32, "out_total")
        }
    })
}

/// Makes room in a list for at least `capacity` items, keeping what it holds. Touches the one
/// header and nothing else, so it takes no world: a system running on several threads grows the
/// lists of its own rows on each of them. See [`ListHeader::reserve`].
///
/// # Safety
///
/// `header` must point at a list component's header in Bevy's storage, as a chunk or
/// [`abyss_entity_list_pointer`] gave it, and nothing else may read or write that list meanwhile.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_list_reserve(header: *mut ListHeader, capacity: u32) -> i32 {
    guard(|| {
        if header.is_null() {
            return Err(AbyssError::NullArgument("header"));
        }

        // SAFETY: forwarded to the caller's obligations.
        unsafe { &mut *header }.reserve(capacity)
    })
}

/// Writes how many items an entity's list holds to `out_len`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_len` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_len(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_len: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let len = handle.world.list_len(entity, component)?;
        // SAFETY: forwarded to the caller's obligation on `out_len`.
        unsafe { write_out(out_len, len, "out_len") }
    })
}

/// Copies an entity's list's items into `out_bytes`, as many as `capacity` bytes hold, and writes
/// how many items it holds to `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be null or valid for writing `capacity` bytes, and
/// `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_read(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_bytes: *mut u8,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut none = [];
        let out = if out_bytes.is_null() || capacity == 0 {
            &mut none[..]
        } else {
            // SAFETY: the caller guarantees `out_bytes` is valid for `capacity` bytes.
            unsafe { slice::from_raw_parts_mut(out_bytes, capacity as usize) }
        };
        let count = handle.world.read_list(entity, component, out)?;
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// Writes `len` bytes into an entity's list's items, `offset` bytes in.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `len` bytes.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_write(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    offset: u32,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `bytes`.
        let bytes = unsafe { slice_from(bytes, len, "bytes") }?;
        handle.world.write_list(entity, component, offset, bytes)
    })
}

/// Gives an entity's list the `len` bytes at `bytes` as its items, in place of what it held.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `len` bytes.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_set(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `bytes`.
        let bytes = unsafe { slice_from(bytes, len, "bytes") }?;
        handle.world.set_list(entity, component, bytes)
    })
}

/// Makes an entity's list hold `count` items, each new one a copy of the last it held. See
/// [`AbyssWorld::resize_list`].
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_resize(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    count: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.resize_list(entity, component, count)
    })
}

/// Writes where an entity's list's header is in Bevy's storage to `out_header`, for reading and
/// writing its items in place until the next structural change. See [`AbyssWorld::list_pointer`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_header` must be valid for writing a pointer.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_entity_list_pointer(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_header: *mut *mut ListHeader,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let header = handle.world.list_pointer(entity, component)?;
        // SAFETY: forwarded to the caller's obligation on `out_header`.
        unsafe { write_out(out_header, header, "out_header") }
    })
}
